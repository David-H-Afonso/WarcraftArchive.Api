using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Sync;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class SyncMaintenanceService : ISyncMaintenanceService
{
    private readonly AppDbContext _context;
    private readonly ISyncService _syncService;
    private readonly IMediaService _mediaService;
    private readonly IUserDataExportService _exportService;
    private readonly SyncSettings _settings;
    private readonly TimeProvider _timeProvider;

    public SyncMaintenanceService(
        AppDbContext context,
        ISyncService syncService,
        IMediaService mediaService,
        IUserDataExportService exportService,
        IOptions<SyncSettings> settings,
        TimeProvider timeProvider)
    {
        _context = context;
        _syncService = syncService;
        _mediaService = mediaService;
        _exportService = exportService;
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<SyncMaintenanceResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var processedMedia = await _mediaService.ProcessPendingAsync(
            Math.Clamp(_settings.MaxDueCursorsPerPass, 1, 100), cancellationToken);
        var recoveredRuns = await _context.SyncRuns
            .Where(run => run.Status == SyncRunStatuses.Running && run.LeaseExpiresAt <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.Status, SyncRunStatuses.Abandoned)
                .SetProperty(run => run.FinishedAt, now)
                .SetProperty(run => run.ErrorCode, "sync_lease_expired"), cancellationToken);

        var expiredOwnerIds = await _context.SourceRecords.AsNoTracking()
            .Where(record => record.ExpiresAt <= now
                && !_context.SyncRuns.Any(run => run.OwnerUserId == record.OwnerUserId
                    && run.SourceProvider == record.SourceProvider
                    && run.SyncType == record.SyncType
                    && run.TargetKey == record.TargetKey
                    && (run.Status == SyncRunStatuses.Queued || run.Status == SyncRunStatuses.Running)))
            .Select(record => record.OwnerUserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var purgedRecords = 0;
        foreach (var ownerUserId in expiredOwnerIds)
        {
            var export = await _exportService.CreateAsync(ownerUserId, cancellationToken);
            if (export.Response == null) continue;
            purgedRecords += await _context.SourceRecords
                .Where(record => record.OwnerUserId == ownerUserId
                    && record.ExpiresAt <= now
                    && !_context.SyncRuns.Any(run => run.OwnerUserId == record.OwnerUserId
                        && run.SourceProvider == record.SourceProvider
                        && run.SyncType == record.SyncType
                        && run.TargetKey == record.TargetKey
                        && (run.Status == SyncRunStatuses.Queued || run.Status == SyncRunStatuses.Running)))
                .ExecuteDeleteAsync(cancellationToken);
        }

        var queuedRuns = 0;
        var schedules = await _context.SyncSchedules
            .Where(schedule => schedule.Enabled && schedule.NextRunAt <= now)
            .OrderBy(schedule => schedule.NextRunAt)
            .Take(Math.Clamp(_settings.MaxDueCursorsPerPass, 1, 100))
            .ToListAsync(cancellationToken);
        foreach (var schedule in schedules)
        {
            var result = await _syncService.QueueAsync(
                schedule.OwnerUserId,
                new StartSyncRequest(
                    schedule.SourceProvider,
                    schedule.SyncType,
                    Scope: new RefreshScopeRequest(
                        schedule.TargetKind,
                        schedule.TargetEntityType,
                        schedule.TargetEntityId)),
                SyncTriggers.Scheduled,
                cancellationToken);
            schedule.LastRunAt = now;
            schedule.NextRunAt = now.AddMinutes(Math.Max(5, schedule.IntervalMinutes));
            schedule.UpdatedAt = now;
            if (result.Error == null) queuedRuns++;
        }
        await _context.SaveChangesAsync(cancellationToken);

        var dueCursors = await _context.SyncCursors
            .Where(cursor => cursor.AutoRefreshEnabled
                && cursor.NextRefreshAt != null
                && cursor.NextRefreshAt <= now)
            .OrderBy(cursor => cursor.NextRefreshAt)
            .Take(Math.Clamp(_settings.MaxDueCursorsPerPass, 1, 100))
            .ToListAsync(cancellationToken);
        foreach (var cursor in dueCursors)
        {
            var result = await _syncService.QueueAsync(
                cursor.OwnerUserId,
                new StartSyncRequest(
                    cursor.SourceProvider,
                    cursor.SyncType,
                    Scope: new RefreshScopeRequest(cursor.TargetKind, cursor.TargetEntityType, cursor.TargetEntityId)),
                SyncTriggers.Maintenance,
                cancellationToken);
            if (result.Error == null)
            {
                cursor.LastAttemptAt = now;
                cursor.NextRefreshAt = now.AddMinutes(Math.Max(5, _settings.RevalidationIntervalMinutes));
                cursor.UpdatedAt = now;
                queuedRuns++;
            }
        }
        await _context.SaveChangesAsync(cancellationToken);

        var removedMedia = await _mediaService.RemoveOrphanedBlobsAsync(cancellationToken);
        var removedExports = await _exportService.CleanupExpiredAsync(cancellationToken);
        return new SyncMaintenanceResult(recoveredRuns, queuedRuns, purgedRecords, 0,
            processedMedia, removedMedia, removedExports);
    }
}
