using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IOperationsService
{
    Task<BackupResponse?> CreateBackupAsync(CancellationToken cancellationToken = default);
    Task<OperationsMetricsResponse> GetMetricsAsync(CancellationToken cancellationToken = default);
}
