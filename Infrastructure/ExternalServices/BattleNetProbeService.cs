using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Infrastructure.ExternalServices;

public sealed class BattleNetProbeService : IBattleNetProbeService
{
    private static readonly Uri AuthorizationEndpoint = new("https://oauth.battle.net/authorize");
    private static readonly Uri TokenEndpoint = new("https://oauth.battle.net/token");
    private static readonly string[] CollectionTypes =
    [
        "mounts",
        "pets",
        "toys",
        "heirlooms",
        "transmogs",
        "decor",
    ];

    private readonly HttpClient _httpClient;
    private readonly BattleNetSettings _settings;
    private readonly BattleNetProbeStateStore _stateStore;

    public BattleNetProbeService(
        HttpClient httpClient,
        IOptions<BattleNetSettings> settings,
        BattleNetProbeStateStore stateStore)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _stateStore = stateStore;
    }

    public string CreateAuthorizationUrl()
    {
        ValidateSettings();
        var state = _stateStore.Create();
        var redirectUri = string.IsNullOrWhiteSpace(_settings.ProbeRedirectUri)
            ? _settings.RedirectUri
            : _settings.ProbeRedirectUri;
        var query = QueryString.Create(
        [
            new KeyValuePair<string, string?>("response_type", "code"),
            new KeyValuePair<string, string?>("client_id", _settings.ClientId),
            new KeyValuePair<string, string?>("redirect_uri", redirectUri),
            new KeyValuePair<string, string?>("scope", "openid wow.profile"),
            new KeyValuePair<string, string?>("state", state),
        ]);

        return AuthorizationEndpoint + query.ToUriComponent();
    }

    public BattleNetProbeSummary? GetLastSummary() => _stateStore.GetLastSummary();

    public async Task<BattleNetProbeCompletion> CompleteAsync(
        string code,
        string state,
        CancellationToken cancellationToken = default)
    {
        if (!_stateStore.Consume(state))
            return new(null, "invalid_state");
        if (string.IsNullOrWhiteSpace(code))
            return new(null, "invalid_code");

        try
        {
            ValidateSettings();
            using var tokenDocument = await ExchangeCodeAsync(code, cancellationToken);
            var tokenRoot = tokenDocument.RootElement;
            if (!tokenRoot.TryGetProperty("access_token", out var accessTokenElement))
                return new(null, "invalid_token_response");

            var accessToken = accessTokenElement.GetString();
            if (string.IsNullOrWhiteSpace(accessToken))
                return new(null, "invalid_token_response");

            var expiresIn = tokenRoot.TryGetProperty("expires_in", out var expiresElement)
                && expiresElement.TryGetInt32(out var parsedExpiresIn)
                    ? parsedExpiresIn
                    : 0;
            var refreshTokenReturned = tokenRoot.TryGetProperty("refresh_token", out var refreshElement)
                && !string.IsNullOrWhiteSpace(refreshElement.GetString());

            using var userInfo = await GetRequiredJsonAsync(
                new Uri("https://oauth.battle.net/userinfo"),
                accessToken,
                cancellationToken);
            using var profile = await GetRequiredJsonAsync(
                CreateApiUri("/profile/user/wow", "profile"),
                accessToken,
                cancellationToken);

            var (accountCount, characterCount) = CountAccountsAndCharacters(profile.RootElement);
            var resources = new Dictionary<string, BattleNetProbeResourceSummary>(StringComparer.Ordinal);
            foreach (var collectionType in CollectionTypes)
            {
                resources[collectionType] = await GetCollectionSummaryAsync(
                    collectionType,
                    accessToken,
                    cancellationToken);
            }

            var characterTargets = GetCharacterTargets(profile.RootElement).Take(10).ToList();
            CharacterProbeTarget? selectedTarget = null;
            BattleNetProbeResourceSummary? protectedCharacterSummary = null;
            foreach (var target in characterTargets.Where(target => target.ProtectedCharacterUri is not null))
            {
                var candidateSummary = await GetProtectedCharacterSummaryAsync(
                    target.ProtectedCharacterUri!,
                    accessToken,
                    cancellationToken);
                protectedCharacterSummary = candidateSummary;
                if (candidateSummary.Status == "ok")
                {
                    selectedTarget = target;
                    break;
                }
            }

            selectedTarget ??= characterTargets.FirstOrDefault();
            if (selectedTarget is not null)
            {
                resources["reputations"] = await GetCharacterResourceSummaryAsync(
                    selectedTarget.PublicProfileUri,
                    "reputations",
                    accessToken,
                    cancellationToken);
                resources["achievements"] = await GetCharacterResourceSummaryAsync(
                    selectedTarget.PublicProfileUri,
                    "achievements",
                    accessToken,
                    cancellationToken);
                resources["protected_character"] = protectedCharacterSummary ?? new("not_available", null);
            }
            else
            {
                resources["reputations"] = new("not_available", null);
                resources["achievements"] = new("not_available", null);
                resources["protected_character"] = new("not_available", null);
            }

            var summary = new BattleNetProbeSummary(
                IdentityReceived: userInfo.RootElement.ValueKind == JsonValueKind.Object,
                RefreshTokenReturned: refreshTokenReturned,
                AccessTokenExpiresIn: expiresIn,
                AccountCount: accountCount,
                CharacterCount: characterCount,
                Resources: resources);
            _stateStore.SetLastSummary(summary);
            return new(summary, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return new(null, "provider_error");
        }
    }

    private async Task<JsonDocument> ExchangeCodeAsync(string code, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint);
        var credentials = Convert.ToBase64String(
            Encoding.ASCII.GetBytes($"{_settings.ClientId}:{_settings.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = string.IsNullOrWhiteSpace(_settings.ProbeRedirectUri)
                ? _settings.RedirectUri
                : _settings.ProbeRedirectUri,
        });

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Battle.net token exchange failed.", null, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task<JsonDocument> GetRequiredJsonAsync(
        Uri uri,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Battle.net profile request failed.", null, response.StatusCode);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task<BattleNetProbeResourceSummary> GetCollectionSummaryAsync(
        string collectionType,
        string accessToken,
        CancellationToken cancellationToken)
    {
        try
        {
            using var document = await GetRequiredJsonAsync(
                CreateApiUri($"/profile/user/wow/collections/{collectionType}", "profile"),
                accessToken,
                cancellationToken);
            return new("ok", CountFirstArray(document.RootElement, collectionType));
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return new("not_available", null);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new("not_authorized", null);
        }
        catch
        {
            return new("provider_error", null);
        }
    }

    private async Task<BattleNetProbeResourceSummary> GetCharacterResourceSummaryAsync(
        Uri publicProfileUri,
        string resourceType,
        string accessToken,
        CancellationToken cancellationToken)
    {
        if (publicProfileUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(publicProfileUri.Host, $"{_settings.Region}.api.blizzard.com", StringComparison.OrdinalIgnoreCase))
            return new("invalid_provider_link", null);

        try
        {
            var resourceUri = new UriBuilder(publicProfileUri)
            {
                Path = publicProfileUri.AbsolutePath.TrimEnd('/') + "/" + resourceType,
            }.Uri;
            using var document = await GetRequiredJsonAsync(
                resourceUri,
                accessToken,
                cancellationToken);
            return new("ok", CountFirstArray(document.RootElement, resourceType));
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return new("not_available", null);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new("not_authorized", null);
        }
        catch
        {
            return new("provider_error", null);
        }
    }

    private async Task<BattleNetProbeResourceSummary> GetProtectedCharacterSummaryAsync(
        Uri protectedCharacterUri,
        string accessToken,
        CancellationToken cancellationToken)
    {
        if (protectedCharacterUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(protectedCharacterUri.Host, $"{_settings.Region}.api.blizzard.com", StringComparison.OrdinalIgnoreCase))
            return new("invalid_provider_link", null);

        try
        {
            using var document = await GetRequiredJsonAsync(
                protectedCharacterUri,
                accessToken,
                cancellationToken);
            return new(document.RootElement.ValueKind == JsonValueKind.Object ? "ok" : "invalid_payload", null);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return new("not_available", null);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new("not_authorized", null);
        }
        catch
        {
            return new("provider_error", null);
        }
    }

    private Uri CreateApiUri(string path, string namespaceType)
    {
        var query = QueryString.Create(
        [
            new KeyValuePair<string, string?>("namespace", $"{namespaceType}-{_settings.Region}"),
            new KeyValuePair<string, string?>("locale", _settings.Locale),
        ]);
        return new Uri($"https://{_settings.Region}.api.blizzard.com{path}{query.ToUriComponent()}");
    }

    private static (int AccountCount, int CharacterCount) CountAccountsAndCharacters(JsonElement root)
    {
        if (!root.TryGetProperty("wow_accounts", out var accounts)
            || accounts.ValueKind != JsonValueKind.Array)
            return (0, 0);

        var characters = 0;
        foreach (var account in accounts.EnumerateArray())
        {
            if (account.TryGetProperty("characters", out var accountCharacters)
                && accountCharacters.ValueKind == JsonValueKind.Array)
                characters += accountCharacters.GetArrayLength();
        }

        return (accounts.GetArrayLength(), characters);
    }

    private static IEnumerable<CharacterProbeTarget> GetCharacterTargets(JsonElement root)
    {
        if (!root.TryGetProperty("wow_accounts", out var accounts)
            || accounts.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (var account in accounts.EnumerateArray())
        {
            if (!account.TryGetProperty("characters", out var characters)
                || characters.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var entry in characters.EnumerateArray())
            {
                if (!TryGetLinkedUri(entry, "character", out var publicProfileUri))
                    continue;

                Uri? protectedCharacterUri = null;
                if (entry.TryGetProperty("protected_character", out var protectedCharacter)
                    && protectedCharacter.ValueKind == JsonValueKind.Object
                    && protectedCharacter.TryGetProperty("href", out var hrefElement))
                    Uri.TryCreate(hrefElement.GetString(), UriKind.Absolute, out protectedCharacterUri);
                yield return new CharacterProbeTarget(publicProfileUri, protectedCharacterUri);
            }
        }
    }

    private static bool TryGetLinkedUri(JsonElement source, string propertyName, out Uri uri)
    {
        uri = null!;
        if (!source.TryGetProperty(propertyName, out var link)
            || link.ValueKind != JsonValueKind.Object)
            return false;

        if (link.TryGetProperty("href", out var directHref)
            && Uri.TryCreate(directHref.GetString(), UriKind.Absolute, out var directUri))
        {
            uri = directUri;
            return true;
        }

        if (link.TryGetProperty("key", out var key)
            && key.ValueKind == JsonValueKind.Object
            && key.TryGetProperty("href", out var keyHref)
            && Uri.TryCreate(keyHref.GetString(), UriKind.Absolute, out var keyUri))
        {
            uri = keyUri;
            return true;
        }

        return false;
    }

    private sealed record CharacterProbeTarget(Uri PublicProfileUri, Uri? ProtectedCharacterUri);

    private static int? CountFirstArray(JsonElement root, string preferredProperty)
    {
        if (root.TryGetProperty(preferredProperty, out var preferred)
            && preferred.ValueKind == JsonValueKind.Array)
            return preferred.GetArrayLength();

        foreach (var property in root.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
                return property.Value.GetArrayLength();
        }

        return null;
    }

    private void ValidateSettings()
    {
        if (string.IsNullOrWhiteSpace(_settings.ClientId)
            || string.IsNullOrWhiteSpace(_settings.ClientSecret)
            || !Uri.TryCreate(_settings.RedirectUri, UriKind.Absolute, out var redirectUri)
            || redirectUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(_settings.Region, "eu", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(_settings.Locale))
            throw new InvalidOperationException("Battle.net probe configuration is incomplete or invalid.");
    }
}
