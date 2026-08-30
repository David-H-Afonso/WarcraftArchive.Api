using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;

namespace WarcraftArchive.Api.Infrastructure.ExternalServices;

public sealed class BlizzardGameDataClient : IBlizzardGameDataClient
{
    private static readonly IReadOnlyDictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["mount"] = "mount",
        ["faction"] = "faction",
        ["achievement"] = "achievement",
        ["playable-race"] = "playable-race",
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly BattleNetSettings _battleNetSettings;
    private readonly GameDataSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    public BlizzardGameDataClient(
        IHttpClientFactory httpClientFactory,
        IOptions<BattleNetSettings> battleNetSettings,
        IOptions<GameDataSettings> settings,
        TimeProvider timeProvider)
    {
        _httpClientFactory = httpClientFactory;
        _battleNetSettings = battleNetSettings.Value;
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<GameDataIndexPage?> GetIndexPageAsync(
        string entityType,
        string locale,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!Paths.TryGetValue(entityType, out var path)) return null;
        if (!IsValidLocale(locale) || page < 1 || pageSize < 1) return null;
        if (page > 1) return new GameDataIndexPage([], page, 1, true);
        var uri = BuildUri($"/data/wow/{path}/index", locale, null, null);
        using var document = await GetAsync(uri, cancellationToken);
        if (document == null) return null;

        var items = ParseIndexItems(document.RootElement, path);
        return new GameDataIndexPage(items, 1, 1, true);
    }

    public async Task<GameDataDetail?> GetDetailAsync(
        string entityType,
        string externalId,
        string locale,
        CancellationToken cancellationToken = default)
    {
        if (!Paths.TryGetValue(entityType, out var path)
            || !IsValidLocale(locale)
            || !int.TryParse(externalId, out var id)
            || id < 1)
            return null;

        var detailUri = BuildUri($"/data/wow/{path}/{id}", locale, null, null);
        using var document = await GetAsync(detailUri, cancellationToken);
        if (document == null) return null;
        var root = document.RootElement;
        var name = GetString(root, "name") ?? externalId;
        var description = GetString(root, "description") ?? GetString(root, "short_description");
        var iconUrl = GetString(root, "icon_url");
        var mediaHref = GetFirstArrayObjectString(root, "creature_displays", "key", "href")
            ?? GetFirstArrayObjectString(root, "items", "media", "key", "href");
        if (mediaHref != null && Uri.TryCreate(mediaHref, UriKind.Absolute, out var mediaUri))
        {
            using var media = await GetAsync(mediaUri, cancellationToken);
            if (media != null) iconUrl ??= GetMediaAsset(media.RootElement, "icon");
        }
        var sourceUrl = detailUri.AbsoluteUri;
        var sourceType = GetNestedString(root, "source", "type");
        var sourceName = GetNestedString(root, "source", "name");
        var aliases = GetStringArray(root, "aliases");
        return new GameDataDetail(externalId, name, description, iconUrl, sourceUrl, sourceType, sourceName, aliases, root.GetRawText());
    }

    public async Task<GameDataMedia?> DownloadMediaAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || !IsAllowedMediaHost(uri.Host)) return null;
        using var response = await _httpClientFactory.CreateClient("gamedata").GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is not ("image/png" or "image/jpeg" or "image/gif" or "image/webp")) return null;
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (bytes.LongLength == 0 || bytes.LongLength > Math.Max(1, _settings.MaxResponseBytes)) return null;
        return new GameDataMedia(bytes, contentType);
    }

    public async Task<string?> GetMediaUrlAsync(
        string entityType,
        string externalId,
        string locale,
        CancellationToken cancellationToken = default)
    {
        if (!Paths.TryGetValue(entityType, out var path)
            || !IsValidLocale(locale)
            || !int.TryParse(externalId, out var id)
            || id < 1)
            return null;

        using var document = await GetAsync(BuildUri($"/data/wow/media/{path}/{id}", locale, null, null), cancellationToken);
        return document == null
            ? null
            : GetMediaAsset(document.RootElement, "main")
                ?? GetMediaAsset(document.RootElement, "avatar")
                ?? GetMediaAsset(document.RootElement, "inset")
                ?? GetMediaAsset(document.RootElement, "zoom");
    }

    private async Task<JsonDocument?> GetAsync(Uri uri, CancellationToken cancellationToken)
    {
        var token = await GetAccessTokenAsync(cancellationToken);
        if (token == null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _httpClientFactory.CreateClient("gamedata").SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            InvalidateToken();
            token = await GetAccessTokenAsync(cancellationToken);
            if (token == null) return null;
            using var retry = new HttpRequestMessage(HttpMethod.Get, uri);
            retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var retryResponse = await _httpClientFactory.CreateClient("gamedata").SendAsync(
                retry, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return await ParseResponseAsync(retryResponse, cancellationToken);
        }
        return await ParseResponseAsync(response, cancellationToken);
    }

    private async Task<JsonDocument?> ParseResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode) return null;
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (bytes.LongLength > Math.Max(1, _settings.MaxResponseBytes)) return null;
        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
    }

    private async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken != null && _accessTokenExpiresAt > _timeProvider.GetUtcNow().AddSeconds(
                Math.Max(1, _settings.ClientTokenSkewSeconds)))
            return _accessToken;

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken != null && _accessTokenExpiresAt > _timeProvider.GetUtcNow().AddSeconds(
                    Math.Max(1, _settings.ClientTokenSkewSeconds)))
                return _accessToken;
            if (string.IsNullOrWhiteSpace(_battleNetSettings.ClientId)
                || string.IsNullOrWhiteSpace(_battleNetSettings.ClientSecret))
                return null;

            using var request = new HttpRequestMessage(HttpMethod.Post, "https://oauth.battle.net/token");
            var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes(
                $"{_battleNetSettings.ClientId}:{_battleNetSettings.ClientSecret}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
            });
            using var response = await _httpClientFactory.CreateClient("gamedata").SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var token = GetString(document.RootElement, "access_token");
            if (string.IsNullOrWhiteSpace(token)) return null;
            var expiresIn = GetInt32(document.RootElement, "expires_in") ?? 3600;
            _accessToken = token;
            _accessTokenExpiresAt = _timeProvider.GetUtcNow().AddSeconds(Math.Max(60, expiresIn));
            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private void InvalidateToken()
    {
        _accessToken = null;
        _accessTokenExpiresAt = DateTimeOffset.MinValue;
    }

    private Uri BuildUri(string path, string locale, int? page, int? pageSize)
    {
        var query = new List<KeyValuePair<string, string?>>
        {
            new("namespace", $"static-{_settings.Region}"),
            new("locale", locale),
        };
        if (page.HasValue) query.Add(new("_page", page.Value.ToString()));
        if (pageSize.HasValue) query.Add(new("_pageSize", pageSize.Value.ToString()));
        return new Uri($"https://{_settings.Region}.api.blizzard.com{path}{QueryString.Create(query).ToUriComponent()}");
    }

    private bool IsValidLocale(string locale) => string.Equals(locale, _settings.PrimaryLocale, StringComparison.Ordinal)
        || string.Equals(locale, _settings.FallbackLocale, StringComparison.Ordinal);

    private static IReadOnlyList<GameDataIndexItem> ParseIndexItems(JsonElement root, string propertyName)
    {
        var pluralName = propertyName switch
        {
            "mount" => "mounts",
            "faction" => "factions",
            "achievement" => "achievements",
            _ => propertyName + "s",
        };
        if (!root.TryGetProperty(pluralName, out var entries) || entries.ValueKind != JsonValueKind.Array)
            return [];
        var items = new List<GameDataIndexItem>();
        foreach (var entry in entries.EnumerateArray())
        {
            var id = GetScalar(entry, "id");
            var name = GetString(entry, "name");
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                items.Add(new GameDataIndexItem(id, name, GetNestedString(entry, "key", "href"), entry.GetRawText()));
        }
        return items;
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? GetScalar(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value)) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
    }

    private static int? GetInt32(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.TryGetInt32(out var result) ? result : null;

    private static string? GetNestedString(JsonElement root, params string[] path)
    {
        var current = root;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current)) return null;
        }
        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }

    private static string? GetFirstArrayObjectString(JsonElement root, string arrayName, params string[] path)
    {
        if (!root.TryGetProperty(arrayName, out var values) || values.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var value in values.EnumerateArray())
        {
            var result = GetNestedString(value, path);
            if (!string.IsNullOrWhiteSpace(result)) return result;
        }
        return null;
    }

    private static IReadOnlyList<string> GetStringArray(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var values) || values.ValueKind != JsonValueKind.Array) return [];
        return values.EnumerateArray()
            .Where(value => value.ValueKind == JsonValueKind.String)
            .Select(value => value.GetString()!)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Take(20)
            .ToArray();
    }

    private static string? GetMediaAsset(JsonElement root, string key)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string? fallback = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var value = GetString(asset, "value");
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (GetString(asset, "key") == key) return value;
            // Blizzard media responses use different names across entity types.
            // Prefer the requested key, but keep the first usable asset as a fallback.
            fallback ??= value;
        }
        return fallback;
    }

    private static bool IsAllowedMediaHost(string host) =>
        string.Equals(host, "render.worldofwarcraft.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".worldofwarcraft.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".blizzard.com", StringComparison.OrdinalIgnoreCase);
}
