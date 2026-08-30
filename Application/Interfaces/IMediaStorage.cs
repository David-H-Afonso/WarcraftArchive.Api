namespace WarcraftArchive.Api.Application.Interfaces;

public interface IMediaStorage
{
    Task<MediaStoreResult> PutAsync(
        Stream content,
        string contentType,
        int maxBytes,
        CancellationToken cancellationToken = default);

    string ResolvePath(string storageKey);

    Task<int> RemoveOrphansAsync(
        IReadOnlySet<string> referencedStorageKeys,
        TimeSpan minimumAge,
        CancellationToken cancellationToken = default);
}

public sealed record MediaStoreResult(
    bool Success,
    string? ContentHash,
    string? StorageKey,
    string? ContentType,
    long ByteLength,
    string? ErrorCode);
