namespace WarcraftArchive.Api.Application.Interfaces;

public sealed record SyncMaintenanceResult(
    int RecoveredRuns,
    int QueuedRuns,
    int PurgedRecords,
    int RemovedSchedules,
    int ProcessedMedia = 0,
    int RemovedMedia = 0,
    int RemovedExports = 0);

public interface ISyncMaintenanceService
{
    Task<SyncMaintenanceResult> RunOnceAsync(CancellationToken cancellationToken = default);
}
