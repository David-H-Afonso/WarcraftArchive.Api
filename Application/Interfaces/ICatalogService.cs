using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface ICatalogService
{
    Task<CatalogSearchResponse> SearchAsync(
        string? query,
        string? entityType,
        string? locale,
        int take,
        CancellationToken cancellationToken = default);

    Task<CatalogEntryResponse?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<CatalogEntryResponse?> ResolveDetailAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<CatalogImageDescriptor?> GetImageAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<CatalogSyncResponse> SyncAsync(
        string entityType,
        CancellationToken cancellationToken = default);
}

public sealed record CatalogImageDescriptor(string Path, string ContentType, string ContentHash, DateTime FetchedAt);
