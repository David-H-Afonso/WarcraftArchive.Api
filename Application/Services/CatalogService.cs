using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Catalog;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class CatalogService : ICatalogService
{
    private readonly AppDbContext _context;
    private readonly IBlizzardGameDataClient _client;
    private readonly GameDataSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly IMediaStorage _mediaStorage;

    public CatalogService(
        AppDbContext context,
        IBlizzardGameDataClient client,
        IOptions<GameDataSettings> settings,
        TimeProvider timeProvider,
        IMediaStorage mediaStorage)
    {
        _context = context;
        _client = client;
        _settings = settings.Value;
        _timeProvider = timeProvider;
        _mediaStorage = mediaStorage;
    }

    public async Task<CatalogSearchResponse> SearchAsync(
        string? query,
        string? entityType,
        string? locale,
        int take,
        CancellationToken cancellationToken = default)
    {
        var selectedLocale = IsSupportedLocale(locale) ? locale! : _settings.PrimaryLocale;
        var normalizedQuery = NormalizeSearch(query);
        var normalizedType = NormalizeType(entityType);
        var records = _context.CatalogEntries.AsNoTracking()
            .Where(entry => entry.Locale == selectedLocale);
        if (normalizedType != null) records = records.Where(entry => entry.EntityType == normalizedType);
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
            records = records.Where(entry => entry.SearchText.Contains(normalizedQuery));

        var total = await records.CountAsync(cancellationToken);
        var items = await records.OrderBy(entry => entry.Name)
            .ThenBy(entry => entry.ExternalId)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(cancellationToken);
        return new CatalogSearchResponse(items.Select(ToResponse).ToArray(), total, selectedLocale, true);
    }

    public async Task<CatalogEntryResponse?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entry = await _context.CatalogEntries.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        return entry == null ? null : ToResponse(entry);
    }

    public async Task<CatalogEntryResponse?> ResolveDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entry = await _context.CatalogEntries
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (entry == null) return null;
        var detail = await _client.GetDetailAsync(
            entry.EntityType, entry.ExternalId, entry.Locale, cancellationToken);
        if (detail == null) return ToResponse(entry);

        var now = UtcNow();
        await ApplyDetailAsync(entry, detail, now, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return ToResponse(entry);
    }

    private async Task ApplyDetailAsync(
        CatalogEntry entry,
        GameDataDetail detail,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var hash = Hash(detail.RawJson);
        if (!string.Equals(entry.PayloadHash, hash, StringComparison.Ordinal))
        {
            var latestRevision = await _context.CatalogEntryRevisions
                .Where(candidate => candidate.CatalogEntryId == entry.Id)
                .MaxAsync(candidate => (int?)candidate.RevisionNumber, cancellationToken) ?? 0;
            var revision = Math.Max(entry.CurrentRevisionNumber, latestRevision);
            _context.CatalogEntryRevisions.Add(new CatalogEntryRevision
            {
                CatalogEntryId = entry.Id,
                RevisionNumber = revision + 1,
                PayloadJson = detail.RawJson,
                PayloadHash = hash,
                ChangedPathsJson = JsonSerializer.Serialize(GetChangedPaths(entry.PayloadJson, detail.RawJson)),
                FetchedAt = now,
                CreatedAt = now,
            });
            entry.CurrentRevisionNumber = revision + 1;
            entry.LastChangedAt = entry.PayloadHash.Length == 0 ? null : now;
        }
        entry.Name = detail.Name;
        entry.Description = detail.Description;
        entry.IconUrl = IsSafeHttpsUrl(detail.IconUrl) ? detail.IconUrl : null;
        if (entry.IconUrl != null && Uri.TryCreate(entry.IconUrl, UriKind.Absolute, out var iconUri))
        {
            var media = await _client.DownloadMediaAsync(iconUri, cancellationToken);
            if (media != null)
            {
                await using var stream = new MemoryStream(media.Body, writable: false);
                var stored = await _mediaStorage.PutAsync(stream, media.ContentType, _settings.MaxResponseBytes, cancellationToken);
                if (stored.Success)
                {
                    entry.LocalImageStorageKey = stored.StorageKey;
                    entry.LocalImageContentType = stored.ContentType;
                    entry.LocalImageHash = stored.ContentHash;
                    entry.LocalImageFetchedAt = now;
                }
            }
        }
        entry.SourceUrl = IsSafeHttpsUrl(detail.SourceUrl) ? detail.SourceUrl : entry.SourceUrl;
        entry.AliasesJson = JsonSerializer.Serialize(detail.Aliases.Take(20));
        entry.SearchText = BuildSearchText(entry.Name, entry.FallbackName, detail.Aliases);
        entry.PayloadJson = detail.RawJson;
        entry.PayloadHash = hash;
        entry.ValidatedAt = now;
        entry.ExpiresAt = now.AddDays(Math.Max(1, _settings.RetentionDays));
        entry.UpdatedAt = now;
    }

    public async Task<CatalogImageDescriptor?> GetImageAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entry = await _context.CatalogEntries.AsNoTracking().FirstOrDefaultAsync(candidate =>
            candidate.Id == id && candidate.LocalImageStorageKey != null, cancellationToken);
        if (entry?.LocalImageStorageKey == null || entry.LocalImageContentType == null || entry.LocalImageHash == null || entry.LocalImageFetchedAt == null)
            return null;
        var path = _mediaStorage.ResolvePath(entry.LocalImageStorageKey);
        return File.Exists(path)
            ? new CatalogImageDescriptor(path, entry.LocalImageContentType, entry.LocalImageHash, entry.LocalImageFetchedAt.Value)
            : null;
    }

    public async Task<CatalogSyncResponse> SyncAsync(
        string entityType,
        CancellationToken cancellationToken = default)
    {
        var type = NormalizeType(entityType);
        if (type == null || !_settings.EntityTypes.Contains(type, StringComparer.OrdinalIgnoreCase))
            return new(entityType, 0, 0, 0, 0, 0, _settings.PrimaryLocale, false, UtcNow(), "unsupported_entity_type");

        var primary = await ReadAllPagesAsync(type, _settings.PrimaryLocale, cancellationToken);
        var usedFallback = false;
        if (primary == null || primary.Count == 0)
        {
            primary = await ReadAllPagesAsync(type, _settings.FallbackLocale, cancellationToken);
            usedFallback = true;
        }
        if (primary == null)
            return new(type, 0, 0, 0, 0, 0, _settings.PrimaryLocale, usedFallback, UtcNow(), "provider_unavailable");

        var locale = usedFallback ? _settings.FallbackLocale : _settings.PrimaryLocale;
        var now = UtcNow();
        var existing = await _context.CatalogEntries
            .Where(entry => entry.SourceProvider == "blizzard" && entry.EntityType == type && entry.Locale == locale)
            .ToListAsync(cancellationToken);
        var existingById = existing.ToDictionary(entry => entry.ExternalId, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var created = 0;
        var updated = 0;
        var skipped = 0;

        foreach (var item in primary)
        {
            if (!seen.Add(item.ExternalId)) continue;
            var hash = Hash(item.RawJson);
            if (!existingById.TryGetValue(item.ExternalId, out var entry))
            {
                entry = new CatalogEntry
                {
                    SourceProvider = "blizzard",
                    EntityType = type,
                    ExternalId = item.ExternalId,
                    Namespace = $"static-{_settings.Region}",
                    Locale = locale,
                    CreatedAt = now,
                };
                _context.CatalogEntries.Add(entry);
                existingById[item.ExternalId] = entry;
                created++;
            }
            else if (entry.PayloadHash == hash && entry.IsAvailable)
            {
                skipped++;
            }
            else
            {
                updated++;
            }

            if (entry.PayloadHash != hash || !entry.IsAvailable || string.IsNullOrWhiteSpace(entry.PayloadJson))
            {
                var latestRevision = await _context.CatalogEntryRevisions
                    .Where(candidate => candidate.CatalogEntryId == entry.Id)
                    .MaxAsync(candidate => (int?)candidate.RevisionNumber, cancellationToken) ?? 0;
                var revision = Math.Max(entry.CurrentRevisionNumber, latestRevision);
                _context.CatalogEntryRevisions.Add(new CatalogEntryRevision
                {
                    CatalogEntry = entry,
                    RevisionNumber = revision + 1,
                    PayloadJson = item.RawJson,
                    PayloadHash = hash,
                    ChangedPathsJson = JsonSerializer.Serialize(GetChangedPaths(entry.PayloadJson, item.RawJson)),
                    FetchedAt = now,
                    CreatedAt = now,
                });
                entry.CurrentRevisionNumber = revision + 1;
            }
            entry.Name = item.Name;
            entry.SourceUrl = IsSafeHttpsUrl(item.Href) ? item.Href : entry.SourceUrl;
            entry.PayloadJson = item.RawJson;
            entry.PayloadHash = hash;
            entry.SearchText = BuildSearchText(entry.Name, entry.FallbackName, []);
            entry.IsAvailable = true;
            entry.FetchedAt = now;
            entry.ValidatedAt = now;
            entry.ExpiresAt = now.AddDays(Math.Max(1, _settings.RetentionDays));
            entry.UpdatedAt = now;

            var needsDetail = entry.LocalImageStorageKey == null || string.IsNullOrWhiteSpace(entry.Description);
            var detail = needsDetail
                ? await _client.GetDetailAsync(type, entry.ExternalId, locale, cancellationToken)
                : null;
            if (detail != null)
            {
                await ApplyDetailAsync(entry, detail, now, cancellationToken);
                // Keep the index payload as the sync watermark. Detail data and
                // media can be refreshed without making an unchanged index look updated.
                entry.PayloadJson = item.RawJson;
                entry.PayloadHash = hash;
            }
        }

        var unavailable = 0;
        foreach (var entry in existing.Where(entry => !seen.Contains(entry.ExternalId) && entry.IsAvailable))
        {
            entry.IsAvailable = false;
            entry.UpdatedAt = now;
            entry.LastChangedAt = now;
            unavailable++;
        }
        await _context.SaveChangesAsync(cancellationToken);
        return new(type, primary.Count, created, updated, skipped, unavailable, locale, usedFallback, now);
    }

    private async Task<List<GameDataIndexItem>?> ReadAllPagesAsync(
        string entityType,
        string locale,
        CancellationToken cancellationToken)
    {
        var all = new List<GameDataIndexItem>();
        var pageSize = Math.Clamp(_settings.PageSize, 1, 1000);
        var maxPages = Math.Clamp(_settings.MaxPagesPerSync, 1, 1000);
        for (var page = 1; page <= maxPages; page++)
        {
            var result = await _client.GetIndexPageAsync(entityType, locale, page, pageSize, cancellationToken);
            if (result == null) return null;
            all.AddRange(result.Items);
            if (result.Complete || result.Items.Count == 0 || page >= result.PageCount) break;
        }
        return all;
    }

    private static string BuildSearchText(string name, string? fallbackName, IEnumerable<string> aliases) =>
        NormalizeSearch(string.Join(' ', new[] { name, fallbackName }.Concat(aliases).Where(value => !string.IsNullOrWhiteSpace(value)))) ?? string.Empty;

    private static string? NormalizeSearch(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private static string? NormalizeType(string? value)
    {
        var normalized = NormalizeSearch(value);
        return normalized is "mounts" ? "mount" : normalized is "factions" ? "faction" : normalized is "achievements" ? "achievement" : normalized;
    }

    private bool IsSupportedLocale(string? locale) => locale is not null
        && (string.Equals(locale, _settings.PrimaryLocale, StringComparison.OrdinalIgnoreCase)
            || string.Equals(locale, _settings.FallbackLocale, StringComparison.OrdinalIgnoreCase));

    private static bool IsSafeHttpsUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static IReadOnlyList<string> GetChangedPaths(string previousJson, string currentJson)
    {
        if (string.IsNullOrWhiteSpace(previousJson) || previousJson == "{}") return ["/"];
        try
        {
            var previous = JsonNode.Parse(previousJson) as JsonObject;
            var current = JsonNode.Parse(currentJson) as JsonObject;
            if (previous == null || current == null) return ["/"];
            return previous.Select(property => property.Key).Concat(current.Select(property => property.Key))
                .Distinct(StringComparer.Ordinal)
                .Where(key => !JsonNode.DeepEquals(previous[key], current[key]))
                .Select(key => $"/{key.Replace("~", "~0").Replace("/", "~1")}")
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
        }
        catch (JsonException)
        {
            return ["/"];
        }
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private static CatalogEntryResponse ToResponse(CatalogEntry entry) => new(
        entry.Id,
        entry.EntityType,
        entry.ExternalId,
        entry.Name,
        entry.FallbackName,
        entry.Description,
        entry.IconUrl,
        entry.LocalImageStorageKey == null ? null : $"/api/catalog/{entry.Id}/image",
        entry.SourceUrl,
        BuildWowheadUrl(entry),
        JsonSerializer.Deserialize<List<string>>(entry.AliasesJson) ?? [],
        entry.IsAvailable,
        entry.ExpiresAt <= DateTime.UtcNow,
        entry.FetchedAt,
        entry.ExpiresAt,
        entry.LastChangedAt,
        entry.SourceProvider,
        entry.Namespace,
        entry.Locale,
        entry.CurrentRevisionNumber);

    private static string BuildWowheadUrl(CatalogEntry entry) => entry.EntityType == "mount"
        ? $"https://www.wowhead.com/mount={Uri.EscapeDataString(entry.ExternalId)}/{Slug(entry.Name)}"
        : $"https://www.wowhead.com/search?q={Uri.EscapeDataString(entry.Name)}";

    private static string Slug(string value) => string.Join('-', value.ToLowerInvariant()
        .Split([' ', '\'', ':', ',', '.'], StringSplitOptions.RemoveEmptyEntries));
}
