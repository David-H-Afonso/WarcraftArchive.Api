using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IMediaService
{
    Task<(MediaIngestResponse? Response, string? Error)> IngestAsync(
        Guid ownerUserId,
        Guid assetId,
        CancellationToken cancellationToken = default);

    Task<MediaFileDescriptor?> GetFileAsync(
        Guid ownerUserId,
        Guid assetId,
        CancellationToken cancellationToken = default);

    Task<int> ProcessPendingAsync(
        int take,
        CancellationToken cancellationToken = default);

    Task<int> RemoveOrphanedBlobsAsync(CancellationToken cancellationToken = default);
}

public sealed record MediaFileDescriptor(
    string Path,
    string ContentType,
    long ByteLength,
    string ContentHash,
    DateTime FetchedAt,
    DateTime ExpiresAt);
