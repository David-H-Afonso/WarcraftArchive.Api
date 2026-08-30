using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IUserDataExportService
{
    Task<(CreateOwnerExportResponse? Response, string? Error)> CreateAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken = default);

    Task<OwnerExportFileDescriptor?> GetFileAsync(
        Guid ownerUserId,
        Guid exportId,
        CancellationToken cancellationToken = default);

    Task<(int PurgedRecords, string? Error)> PurgeExternalAsync(
        Guid ownerUserId,
        ExternalPurgeRequest request,
        CancellationToken cancellationToken = default);

    Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default);
}

public sealed record OwnerExportFileDescriptor(
    string Path,
    string FileName,
    long ByteLength,
    string ContentHash);
