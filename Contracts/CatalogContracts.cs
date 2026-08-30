namespace WarcraftArchive.Api.Contracts;

public sealed record CatalogSearchResponse(
    IReadOnlyList<CatalogEntryResponse> Items,
    int Total,
    string Locale,
    bool FromLocalDatabase);

public sealed record CatalogEntryResponse(
    Guid Id,
    string EntityType,
    string ExternalId,
    string Name,
    string? FallbackName,
    string? Description,
    string? IconUrl,
    string? LocalImageUrl,
    string? SourceUrl,
    string? WowheadUrl,
    IReadOnlyList<string> Aliases,
    bool IsAvailable,
    bool IsExpired,
    DateTime FetchedAt,
    DateTime ExpiresAt,
    DateTime? LastChangedAt,
    string SourceProvider,
    string Namespace,
    string Locale,
    int RevisionNumber);

public sealed record CatalogSyncResponse(
    string EntityType,
    int ItemsRead,
    int ItemsCreated,
    int ItemsUpdated,
    int ItemsSkipped,
    int ItemsMarkedUnavailable,
    string Locale,
    bool UsedFallback,
    DateTime CompletedAt,
    string? ErrorCode = null);

public sealed record CatalogRevisionResponse(
    int RevisionNumber,
    IReadOnlyList<string> ChangedPaths,
    DateTime FetchedAt,
    string PayloadHash);
