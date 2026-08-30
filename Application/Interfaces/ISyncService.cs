using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface ISyncService
{
    Task<SyncStartResult> StartAsync(
        Guid ownerUserId,
        StartSyncRequest request,
        CancellationToken cancellationToken = default);

    Task<SyncStartResult> QueueAsync(
        Guid ownerUserId,
        StartSyncRequest request,
        string trigger = "manual",
        CancellationToken cancellationToken = default);

    Task<SyncRunResponse?> ProcessNextQueuedAsync(CancellationToken cancellationToken = default);

    Task<SyncStartResult> CancelAsync(
        Guid ownerUserId,
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<SyncStatusResponse> GetStatusAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string? targetKey = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SyncRunResponse>> GetRunsAsync(
        Guid ownerUserId,
        string? provider,
        string? syncType,
        int take,
        string? targetKey = null,
        CancellationToken cancellationToken = default);

    Task<SyncRunResponse?> GetRunAsync(
        Guid ownerUserId,
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SyncRevisionSummaryResponse>> GetRevisionSummariesAsync(
        Guid ownerUserId,
        Guid sourceRecordId,
        CancellationToken cancellationToken = default);

    Task<SyncRevisionDetailResponse?> GetRevisionAsync(
        Guid ownerUserId,
        Guid sourceRecordId,
        int revisionNumber,
        CancellationToken cancellationToken = default);

    Task<int> PurgeExpiredAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string? targetKey = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SyncScheduleResponse>> GetSchedulesAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken = default);

    Task<SyncScheduleResponse?> UpsertScheduleAsync(
        Guid ownerUserId,
        Guid? scheduleId,
        SyncScheduleRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteScheduleAsync(
        Guid ownerUserId,
        Guid scheduleId,
        CancellationToken cancellationToken = default);
}
