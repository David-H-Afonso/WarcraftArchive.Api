using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Sync;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class SyncService : ISyncService
{
    private readonly AppDbContext _context;
    private readonly IReadOnlyDictionary<string, ISyncProvider> _providers;
    private readonly SyncSettings _settings;
    private readonly TimeProvider _timeProvider;

    public SyncService(
        AppDbContext context,
        IEnumerable<ISyncProvider> providers,
        IOptions<SyncSettings> settings,
        TimeProvider timeProvider)
    {
        _context = context;
        _providers = providers.ToDictionary(provider => provider.Name, StringComparer.OrdinalIgnoreCase);
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<SyncStartResult> StartAsync(
        Guid ownerUserId,
        StartSyncRequest request,
        CancellationToken cancellationToken = default) =>
        await StartInternalAsync(ownerUserId, request, SyncTriggers.Manual, queued: false, cancellationToken);

    public async Task<SyncStartResult> QueueAsync(
        Guid ownerUserId,
        StartSyncRequest request,
        string trigger = SyncTriggers.Manual,
        CancellationToken cancellationToken = default)
    {
        var providerName = Normalize(request.Provider);
        var syncType = Normalize(request.SyncType);
        if (!_providers.TryGetValue(providerName, out var provider) || !provider.Supports(syncType))
            return new(null, "unsupported_sync");
        if (!TryNormalizeScope(request.Scope, out var scope))
            return new(null, "invalid_scope");

        var run = await CreateRunAsync(
            ownerUserId,
            providerName,
            syncType,
            scope,
            request.FixtureScenario,
            trigger,
            SyncRunStatuses.Queued,
            cancellationToken);
        if (run == null)
            return new(null, "sync_already_running", await FindActiveRunIdAsync(
                ownerUserId, providerName, syncType, scope.TargetKey, cancellationToken));
        return new(ToResponse(run), null);
    }

    public async Task<SyncRunResponse?> ProcessNextQueuedAsync(CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        var candidate = await _context.SyncRuns
            .AsNoTracking()
            .Where(run => run.Status == SyncRunStatuses.Queued)
            .OrderBy(run => run.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (candidate == null) return null;

        var claimed = await _context.SyncRuns
            .Where(run => run.Id == candidate.Id && run.Status == SyncRunStatuses.Queued)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.Status, SyncRunStatuses.Running)
                .SetProperty(run => run.StartedAt, now)
                .SetProperty(run => run.LastHeartbeatAt, now)
                .SetProperty(run => run.LeaseExpiresAt, now.AddMinutes(Math.Max(1, _settings.LeaseMinutes))),
                cancellationToken);
        if (claimed == 0) return null;

        _context.ChangeTracker.Clear();
        var run = await _context.SyncRuns.FirstAsync(existing => existing.Id == candidate.Id, cancellationToken);
        if (!_providers.TryGetValue(run.SourceProvider, out var provider))
        {
            await FinishFailureAsync(run, SyncFailureKinds.ProviderUnavailable, "provider_unavailable", cancellationToken);
            return ToResponse(run);
        }

        if (!TryNormalizeScope(new RefreshScopeRequest(run.TargetKind, run.TargetEntityType, run.TargetEntityId), out var scope))
        {
            await FinishFailureAsync(run, SyncFailureKinds.InvalidPayload, "invalid_scope", cancellationToken);
            return ToResponse(run);
        }

        await ExecuteRunAsync(run, provider, scope, cancellationToken);
        return ToResponse(run);
    }

    public async Task<SyncStartResult> CancelAsync(
        Guid ownerUserId,
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        var updated = await _context.SyncRuns
            .Where(run => run.Id == runId
                && run.OwnerUserId == ownerUserId
                && (run.Status == SyncRunStatuses.Queued || run.Status == SyncRunStatuses.Running))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.CancellationRequestedAt, now), cancellationToken);
        if (updated == 0)
        {
            var existing = await GetRunAsync(ownerUserId, runId, cancellationToken);
            return existing == null ? new(null, "not_found") : new(existing, null);
        }

        var run = await _context.SyncRuns.AsNoTracking().FirstAsync(existing => existing.Id == runId, cancellationToken);
        return new(ToResponse(run), null);
    }

    public async Task<SyncStatusResponse> GetStatusAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string? targetKey = null,
        CancellationToken cancellationToken = default)
    {
        provider = Normalize(provider);
        syncType = Normalize(syncType);
        targetKey = string.IsNullOrWhiteSpace(targetKey) ? SyncTargetKinds.Catalog : targetKey.Trim();
        var now = UtcNow();
        await RecoverExpiredRunAsync(ownerUserId, provider, syncType, targetKey, now, cancellationToken);

        var runs = _context.SyncRuns.AsNoTracking().Where(run => run.OwnerUserId == ownerUserId
            && run.SourceProvider == provider
            && run.SyncType == syncType
            && run.TargetKey == targetKey);
        var active = await runs.FirstOrDefaultAsync(run =>
            run.Status == SyncRunStatuses.Queued || run.Status == SyncRunStatuses.Running, cancellationToken);
        var latest = await runs.OrderByDescending(run => run.RequestedAt).FirstOrDefaultAsync(cancellationToken);
        var lastSuccessfulAt = await runs
            .Where(run => run.Status == SyncRunStatuses.Succeeded || run.Status == SyncRunStatuses.NotModified)
            .OrderByDescending(run => run.FinishedAt)
            .Select(run => run.LastSuccessAt)
            .FirstOrDefaultAsync(cancellationToken);

        var records = _context.SourceRecords.AsNoTracking().Where(record =>
            record.OwnerUserId == ownerUserId
            && record.SourceProvider == provider
            && record.SyncType == syncType
            && record.TargetKey == targetKey);
        var validRecords = await records.CountAsync(record => record.IsAvailable && record.ExpiresAt > now, cancellationToken);
        var expiredRecords = await records.CountAsync(record => !record.IsAvailable || record.ExpiresAt <= now, cancellationToken);
        var nextExpiresAt = await records
            .Where(record => record.IsAvailable && record.ExpiresAt > now)
            .Select(record => (DateTime?)record.ExpiresAt)
            .MinAsync(cancellationToken);
        var mediaAssets = await _context.MediaAssets.AsNoTracking().CountAsync(asset =>
            asset.SourceRecord.OwnerUserId == ownerUserId
            && asset.SourceRecord.SourceProvider == provider
            && asset.SourceRecord.SyncType == syncType
            && asset.SourceRecord.TargetKey == targetKey
            && asset.Status == "ready"
            && asset.ExpiresAt > now,
            cancellationToken);

        var freshness = active != null
            ? "syncing"
            : lastSuccessfulAt == null
                ? "never_synced"
                : validRecords == 0
                    ? "expired"
                    : expiredRecords > 0 ? "stale" : "current";
        var canStart = _providers.TryGetValue(provider, out var availableProvider)
            && availableProvider.Supports(syncType);

        return new SyncStatusResponse(
            provider,
            syncType,
            targetKey,
            canStart,
            freshness,
            validRecords,
            expiredRecords,
            mediaAssets,
            lastSuccessfulAt,
            nextExpiresAt,
            active == null ? null : ToResponse(active),
            latest == null ? null : ToResponse(latest));
    }

    public async Task<IReadOnlyList<SyncRunResponse>> GetRunsAsync(
        Guid ownerUserId,
        string? provider,
        string? syncType,
        int take,
        string? targetKey = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.SyncRuns.AsNoTracking().Where(run => run.OwnerUserId == ownerUserId);
        if (!string.IsNullOrWhiteSpace(provider)) query = query.Where(run => run.SourceProvider == Normalize(provider));
        if (!string.IsNullOrWhiteSpace(syncType)) query = query.Where(run => run.SyncType == Normalize(syncType));
        if (!string.IsNullOrWhiteSpace(targetKey)) query = query.Where(run => run.TargetKey == targetKey.Trim());

        var runs = await query.OrderByDescending(run => run.RequestedAt)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(cancellationToken);
        return runs.Select(ToResponse).ToList();
    }

    public async Task<SyncRunResponse?> GetRunAsync(
        Guid ownerUserId,
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var run = await _context.SyncRuns.AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == runId && existing.OwnerUserId == ownerUserId, cancellationToken);
        return run == null ? null : ToResponse(run);
    }

    public async Task<IReadOnlyList<SyncRevisionSummaryResponse>> GetRevisionSummariesAsync(
        Guid ownerUserId,
        Guid sourceRecordId,
        CancellationToken cancellationToken = default)
    {
        var revisions = await _context.SourceRecordRevisions.AsNoTracking()
            .Where(revision => revision.SourceRecordId == sourceRecordId
                && revision.SourceRecord.OwnerUserId == ownerUserId)
            .OrderByDescending(revision => revision.RevisionNumber)
            .ToListAsync(cancellationToken);
        return revisions.Select(revision => new SyncRevisionSummaryResponse(
            revision.RevisionNumber,
            revision.PayloadHash,
            ParseChangedPaths(revision.ChangedPathsJson),
            revision.FetchedAt)).ToList();
    }

    public async Task<SyncRevisionDetailResponse?> GetRevisionAsync(
        Guid ownerUserId,
        Guid sourceRecordId,
        int revisionNumber,
        CancellationToken cancellationToken = default)
    {
        var revision = await _context.SourceRecordRevisions.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.SourceRecordId == sourceRecordId
                && candidate.RevisionNumber == revisionNumber
                && candidate.SourceRecord.OwnerUserId == ownerUserId,
                cancellationToken);
        if (revision == null) return null;
        using var document = JsonDocument.Parse(revision.PayloadJson);
        return new SyncRevisionDetailResponse(
            revision.RevisionNumber,
            document.RootElement.Clone(),
            revision.PayloadHash,
            ParseChangedPaths(revision.ChangedPathsJson),
            revision.FetchedAt);
    }

    public async Task<int> PurgeExpiredAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string? targetKey = null,
        CancellationToken cancellationToken = default)
    {
        provider = Normalize(provider);
        syncType = Normalize(syncType);
        var key = string.IsNullOrWhiteSpace(targetKey) ? SyncTargetKinds.Catalog : targetKey.Trim();
        return await _context.SourceRecords
            .Where(record => record.OwnerUserId == ownerUserId
                && record.SourceProvider == provider
                && record.SyncType == syncType
                && record.TargetKey == key
                && record.ExpiresAt <= UtcNow())
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SyncScheduleResponse>> GetSchedulesAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken = default)
    {
        var schedules = await _context.SyncSchedules.AsNoTracking()
            .Where(schedule => schedule.OwnerUserId == ownerUserId)
            .OrderBy(schedule => schedule.NextRunAt)
            .ToListAsync(cancellationToken);
        return schedules.Select(ToScheduleResponse).ToList();
    }

    public async Task<SyncScheduleResponse?> UpsertScheduleAsync(
        Guid ownerUserId,
        Guid? scheduleId,
        SyncScheduleRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = Normalize(request.Provider);
        var syncType = Normalize(request.SyncType);
        if (!_providers.TryGetValue(provider, out var implementation) || !implementation.Supports(syncType)) return null;
        if (!TryNormalizeScope(request.Scope, out var scope)) return null;
        if (request.IntervalMinutes < 5 || request.IntervalMinutes > 43200) return null;
        if (request.LeadMinutes < 0 || request.LeadMinutes > request.IntervalMinutes) return null;

        var now = UtcNow();
        var schedule = scheduleId.HasValue
            ? await _context.SyncSchedules.FirstOrDefaultAsync(candidate => candidate.Id == scheduleId.Value
                && candidate.OwnerUserId == ownerUserId, cancellationToken)
            : await _context.SyncSchedules.FirstOrDefaultAsync(candidate => candidate.OwnerUserId == ownerUserId
                && candidate.SourceProvider == provider
                && candidate.SyncType == syncType
                && candidate.TargetKey == scope.TargetKey, cancellationToken);
        if (schedule == null)
        {
            schedule = new SyncSchedule
            {
                OwnerUserId = ownerUserId,
                ScopeKey = BuildScopeKey(ownerUserId),
                SourceProvider = provider,
                SyncType = syncType,
                TargetKey = scope.TargetKey,
                CreatedAt = now,
            };
            _context.SyncSchedules.Add(schedule);
        }

        schedule.TargetKind = scope.Kind;
        schedule.TargetEntityType = scope.EntityType;
        schedule.TargetEntityId = scope.EntityId;
        schedule.Enabled = request.Enabled;
        schedule.IntervalMinutes = request.IntervalMinutes;
        schedule.LeadMinutes = request.LeadMinutes;
        schedule.NextRunAt = schedule.NextRunAt == default || schedule.NextRunAt < now
            ? now.AddMinutes(Math.Max(1, request.IntervalMinutes - request.LeadMinutes))
            : schedule.NextRunAt;
        schedule.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        return ToScheduleResponse(schedule);
    }

    public async Task<bool> DeleteScheduleAsync(
        Guid ownerUserId,
        Guid scheduleId,
        CancellationToken cancellationToken = default)
    {
        var deleted = await _context.SyncSchedules
            .Where(schedule => schedule.Id == scheduleId && schedule.OwnerUserId == ownerUserId)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted > 0;
    }

    private async Task<SyncStartResult> StartInternalAsync(
        Guid ownerUserId,
        StartSyncRequest request,
        string trigger,
        bool queued,
        CancellationToken cancellationToken)
    {
        var providerName = Normalize(request.Provider);
        var syncType = Normalize(request.SyncType);
        if (!_providers.TryGetValue(providerName, out var provider) || !provider.Supports(syncType))
            return new(null, "unsupported_sync");
        if (!TryNormalizeScope(request.Scope, out var scope))
            return new(null, "invalid_scope");

        var run = await CreateRunAsync(
            ownerUserId,
            providerName,
            syncType,
            scope,
            request.FixtureScenario,
            trigger,
            queued ? SyncRunStatuses.Queued : SyncRunStatuses.Running,
            cancellationToken);
        if (run == null)
            return new(null, "sync_already_running", await FindActiveRunIdAsync(
                ownerUserId, providerName, syncType, scope.TargetKey, cancellationToken));
        if (queued) return new(ToResponse(run), null);

        await ExecuteRunAsync(run, provider, scope, cancellationToken);
        return new(ToResponse(run), null);
    }

    private async Task<SyncRun?> CreateRunAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        NormalizedScope scope,
        string? scenario,
        string trigger,
        string status,
        CancellationToken cancellationToken)
    {
        var now = UtcNow();
        await AbandonExpiredRunsAsync(ownerUserId, provider, syncType, scope.TargetKey, now, cancellationToken);
        var lastSuccess = await _context.SyncRuns.AsNoTracking()
            .Where(run => run.OwnerUserId == ownerUserId
                && run.SourceProvider == provider
                && run.SyncType == syncType
                && run.TargetKey == scope.TargetKey
                && (run.Status == SyncRunStatuses.Succeeded || run.Status == SyncRunStatuses.NotModified))
            .OrderByDescending(run => run.FinishedAt)
            .Select(run => run.LastSuccessAt)
            .FirstOrDefaultAsync(cancellationToken);
        var run = new SyncRun
        {
            OwnerUserId = ownerUserId,
            ScopeKey = BuildScopeKey(ownerUserId),
            SourceProvider = provider,
            SyncType = syncType,
            Status = status,
            RequestedAt = now,
            StartedAt = status == SyncRunStatuses.Queued ? null : now,
            LeaseExpiresAt = status == SyncRunStatuses.Queued ? null : now.AddMinutes(Math.Max(1, _settings.LeaseMinutes)),
            LastHeartbeatAt = status == SyncRunStatuses.Queued ? null : now,
            ProviderScenario = scenario,
            TargetKind = scope.Kind,
            TargetEntityType = scope.EntityType,
            TargetEntityId = scope.EntityId,
            TargetKey = scope.TargetKey,
            Trigger = trigger,
            LastSuccessAt = lastSuccess,
        };
        _context.SyncRuns.Add(run);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return run;
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            return null;
        }
    }

    private async Task ExecuteRunAsync(
        SyncRun run,
        ISyncProvider provider,
        NormalizedScope scope,
        CancellationToken cancellationToken)
    {
        var cursor = await _context.SyncCursors.AsNoTracking().FirstOrDefaultAsync(existing =>
            existing.OwnerUserId == run.OwnerUserId
            && existing.ScopeKey == run.ScopeKey
            && existing.SourceProvider == run.SourceProvider
            && existing.SyncType == run.SyncType
            && existing.TargetKey == run.TargetKey,
            cancellationToken);
        try
        {
            var maxAttempts = Math.Clamp(_settings.MaxAttempts, 1, 5);
            SyncProviderBatchResult result = SyncProviderBatchResult.Failed(
                SyncFailureKinds.ProviderUnavailable,
                "provider_unavailable");
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                if (await IsCancellationRequestedAsync(run.Id, cancellationToken))
                {
                    await FinishCancelledAsync(run);
                    return;
                }

                run.AttemptCount = attempt;
                run.LastHeartbeatAt = UtcNow();
                run.LeaseExpiresAt = UtcNow().AddMinutes(Math.Max(1, _settings.LeaseMinutes));
                await _context.SaveChangesAsync(cancellationToken);
                try
                {
                    result = await provider.FetchAsync(new SyncProviderRequest(
                        run.Id,
                        run.OwnerUserId,
                        run.SyncType,
                        new RefreshScopeRequest(scope.Kind, scope.EntityType, scope.EntityId),
                        run.ProviderScenario,
                        attempt,
                        cursor?.CursorValue,
                        cursor?.ETag,
                        cursor?.LastModifiedAt), cancellationToken);
                }
                catch (TimeoutException)
                {
                    result = SyncProviderBatchResult.Failed(SyncFailureKinds.Timeout, "provider_timeout");
                }
                catch (HttpRequestException)
                {
                    result = SyncProviderBatchResult.Failed(SyncFailureKinds.ProviderUnavailable, "provider_unavailable");
                }

                if (result.Kind != SyncProviderResultKinds.Failure
                    || !ShouldRetry(result.FailureKind)
                    || attempt == maxAttempts)
                    break;
                await Task.Delay(GetRetryDelay(attempt, result.RetryAfter), _timeProvider, cancellationToken);
            }

            if (result.Kind == SyncProviderResultKinds.Success)
                await ApplySuccessAsync(run, result, scope, cancellationToken);
            else if (result.Kind == SyncProviderResultKinds.NotModified)
                await ApplyNotModifiedAsync(run, result, cancellationToken);
            else
                await FinishFailureAsync(run, result.FailureKind ?? SyncFailureKinds.ProviderUnavailable,
                    result.ErrorCode ?? "provider_unavailable", cancellationToken, result.RetryAfter);
        }
        catch (OperationCanceledException)
        {
            await FinishCancelledAsync(run);
            throw;
        }
        catch
        {
            await FinishUnexpectedFailureAsync(run);
        }
    }

    private async Task ApplySuccessAsync(
        SyncRun run,
        SyncProviderBatchResult result,
        NormalizedScope scope,
        CancellationToken cancellationToken)
    {
        if (!result.Complete || !TryValidateItems(result.Items, out var normalizedItems))
        {
            await FinishFailureAsync(run, result.Complete ? SyncFailureKinds.InvalidPayload : SyncFailureKinds.PartialResponse,
                result.Complete ? "provider_invalid_payload" : "provider_partial_response", cancellationToken);
            return;
        }
        if (scope.Kind != SyncTargetKinds.Entity && normalizedItems.Count == 0)
        {
            await FinishFailureAsync(run, SyncFailureKinds.InvalidPayload, "provider_empty_snapshot", cancellationToken);
            return;
        }

        var now = UtcNow();
        if (!await OwnsActiveLeaseAsync(run.Id, now, cancellationToken))
        {
            await FinishAbandonedAsync(run, now, cancellationToken);
            return;
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var existingRecords = await _context.SourceRecords
            .Where(record => record.OwnerUserId == run.OwnerUserId
                && record.ScopeKey == run.ScopeKey
                && record.SourceProvider == run.SourceProvider
                && record.SyncType == run.SyncType
                && record.TargetKey == run.TargetKey)
            .ToListAsync(cancellationToken);
        var existingByKey = existingRecords.ToDictionary(BuildRecordKey, StringComparer.Ordinal);
        var receivedKeys = new HashSet<string>(StringComparer.Ordinal);
        var created = 0;
        var updated = 0;
        var skipped = 0;
        var expiresAt = now.AddDays(Math.Max(1, _settings.RetentionDays));

        foreach (var item in normalizedItems)
        {
            var key = BuildRecordKey(item);
            receivedKeys.Add(key);
            var hash = Hash(item.NormalizedJson);
            if (!existingByKey.TryGetValue(key, out var record))
            {
                record = new SourceRecord
                {
                    OwnerUserId = run.OwnerUserId,
                    ScopeKey = run.ScopeKey,
                    SourceProvider = run.SourceProvider,
                    SyncType = run.SyncType,
                    TargetKey = run.TargetKey,
                    SourceEntityType = item.EntityType,
                    SourceEntityId = item.EntityId,
                    Namespace = item.Namespace,
                    Locale = item.Locale,
                    CreatedAt = now,
                };
                _context.SourceRecords.Add(record);
                existingByKey[key] = record;
                created++;
            }
            else if (!string.Equals(record.PayloadHash, hash, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(record.PayloadJson)
                || record.PayloadJson == "{}")
            {
                updated++;
            }
            else
            {
                skipped++;
            }

            var isNewRevision = record.CurrentRevisionNumber == 0
                || !string.Equals(record.PayloadHash, hash, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(record.PayloadJson)
                || record.PayloadJson == "{}";
            if (isNewRevision)
            {
                var revisionNumber = record.CurrentRevisionNumber + 1;
                _context.SourceRecordRevisions.Add(new SourceRecordRevision
                {
                    SourceRecord = record,
                    SyncRunId = run.Id,
                    RevisionNumber = revisionNumber,
                    PayloadJson = item.NormalizedJson,
                    PayloadHash = hash,
                    ChangedPathsJson = JsonSerializer.Serialize(GetChangedPaths(record.PayloadJson, item.NormalizedJson)),
                    FetchedAt = now,
                    CreatedAt = now,
                });
                record.CurrentRevisionNumber = revisionNumber;
            }

            record.SourceUrl = item.SourceUrl;
            record.GameBuild = item.GameBuild;
            record.PayloadHash = hash;
            record.PayloadJson = item.NormalizedJson;
            record.ETag = result.ETag;
            record.LastModifiedAt = result.LastModifiedAt;
            record.FetchedAt = now;
            record.ValidatedAt = now;
            record.ExpiresAt = expiresAt;
            record.LicenseOrPolicy = item.LicenseOrPolicy;
            record.IsAvailable = true;
            record.UpdatedAt = now;
            await UpsertMediaReferencesAsync(record, item, now, expiresAt, cancellationToken);
        }

        if (scope.Kind != SyncTargetKinds.Entity)
        {
            foreach (var record in existingRecords.Where(record => !receivedKeys.Contains(BuildRecordKey(record))))
            {
                record.IsAvailable = false;
                record.UpdatedAt = now;
            }
        }

        var cursor = await GetOrCreateCursorAsync(run, scope, cancellationToken);
        cursor.CursorValue = result.Cursor;
        cursor.ETag = result.ETag;
        cursor.LastModifiedAt = result.LastModifiedAt;
        cursor.LastSuccessAt = now;
        cursor.LastAttemptAt = now;
        cursor.ConsecutiveFailures = 0;
        cursor.NextRefreshAt = now.AddMinutes(Math.Max(1, _settings.RevalidationIntervalMinutes));
        cursor.UpdatedAt = now;

        run.Status = SyncRunStatuses.Succeeded;
        run.FinishedAt = now;
        run.ItemsRead = normalizedItems.Count;
        run.ItemsCreated = created;
        run.ItemsUpdated = updated;
        run.ItemsSkipped = skipped;
        run.LastSuccessAt = now;
        run.FailureKind = null;
        run.ErrorCode = null;
        run.RetryAfterAt = null;
        run.ProgressTotal = normalizedItems.Count;
        run.ProgressCompleted = normalizedItems.Count;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ApplyNotModifiedAsync(
        SyncRun run,
        SyncProviderBatchResult result,
        CancellationToken cancellationToken)
    {
        var now = UtcNow();
        if (!await OwnsActiveLeaseAsync(run.Id, now, cancellationToken))
        {
            await FinishAbandonedAsync(run, now, cancellationToken);
            return;
        }

        var records = await _context.SourceRecords
            .Where(record => record.OwnerUserId == run.OwnerUserId
                && record.ScopeKey == run.ScopeKey
                && record.SourceProvider == run.SourceProvider
                && record.SyncType == run.SyncType
                && record.TargetKey == run.TargetKey
                && record.IsAvailable)
            .ToListAsync(cancellationToken);
        if (records.Count == 0 || records.Any(record => record.CurrentRevisionNumber == 0))
        {
            await FinishFailureAsync(run, SyncFailureKinds.InvalidPayload, "not_modified_without_snapshot", cancellationToken);
            return;
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var expiresAt = now.AddDays(Math.Max(1, _settings.RetentionDays));
        foreach (var record in records)
        {
            record.ValidatedAt = now;
            record.ExpiresAt = expiresAt;
            record.UpdatedAt = now;
            if (result.ETag != null) record.ETag = result.ETag;
            if (result.LastModifiedAt.HasValue) record.LastModifiedAt = result.LastModifiedAt;
        }
        var cursor = await GetOrCreateCursorAsync(run, new NormalizedScope(
            run.TargetKind, run.TargetEntityType, run.TargetEntityId, run.TargetKey), cancellationToken);
        cursor.CursorValue = result.Cursor ?? cursor.CursorValue;
        cursor.ETag = result.ETag ?? cursor.ETag;
        cursor.LastModifiedAt = result.LastModifiedAt ?? cursor.LastModifiedAt;
        cursor.LastSuccessAt = now;
        cursor.LastAttemptAt = now;
        cursor.ConsecutiveFailures = 0;
        cursor.NextRefreshAt = now.AddMinutes(Math.Max(1, _settings.RevalidationIntervalMinutes));
        cursor.UpdatedAt = now;

        run.Status = SyncRunStatuses.NotModified;
        run.FinishedAt = now;
        run.ItemsSkipped = records.Count;
        run.LastSuccessAt = now;
        run.FailureKind = null;
        run.ErrorCode = null;
        run.ProgressTotal = records.Count;
        run.ProgressCompleted = records.Count;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task UpsertMediaReferencesAsync(
        SourceRecord record,
        SyncProviderItem item,
        DateTime now,
        DateTime expiresAt,
        CancellationToken cancellationToken)
    {
        if (item.Media == null) return;
        var mediaItems = item.Media
            .Where(media => Uri.TryCreate(media.Url, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps)
            .GroupBy(media => media.Url, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        var mediaUrls = mediaItems.Select(media => media.Url).ToHashSet(StringComparer.Ordinal);
        var staleAssets = await _context.MediaAssets
            .Where(asset => asset.SourceRecordId == record.Id && !mediaUrls.Contains(asset.SourceUrl))
            .ToListAsync(cancellationToken);
        if (staleAssets.Count > 0) _context.MediaAssets.RemoveRange(staleAssets);
        foreach (var media in mediaItems)
        {
            if (!Uri.TryCreate(media.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                continue;
            var asset = await _context.MediaAssets.FirstOrDefaultAsync(existing =>
                existing.SourceRecordId == record.Id && existing.SourceUrl == media.Url,
                cancellationToken);
            if (asset == null)
            {
                asset = new MediaAsset
                {
                    SourceRecord = record,
                    SourceUrl = uri.AbsoluteUri,
                    Role = string.IsNullOrWhiteSpace(media.Role) ? "primary" : media.Role.Trim(),
                    CreatedAt = now,
                };
                _context.MediaAssets.Add(asset);
            }
            asset.Status = asset.MediaBlobId.HasValue ? "ready" : "pending";
            asset.ExpiresAt = expiresAt;
            asset.FetchedAt = asset.FetchedAt == default ? now : asset.FetchedAt;
            asset.UpdatedAt = now;
            asset.ErrorCode = null;
        }
    }

    private async Task<SyncCursor> GetOrCreateCursorAsync(
        SyncRun run,
        NormalizedScope scope,
        CancellationToken cancellationToken)
    {
        var cursor = await _context.SyncCursors.FirstOrDefaultAsync(existing =>
            existing.OwnerUserId == run.OwnerUserId
            && existing.ScopeKey == run.ScopeKey
            && existing.SourceProvider == run.SourceProvider
            && existing.SyncType == run.SyncType
            && existing.TargetKey == run.TargetKey,
            cancellationToken);
        if (cursor != null) return cursor;
        cursor = new SyncCursor
        {
            OwnerUserId = run.OwnerUserId,
            ScopeKey = run.ScopeKey,
            SourceProvider = run.SourceProvider,
            SyncType = run.SyncType,
            TargetKind = scope.Kind,
            TargetEntityType = scope.EntityType,
            TargetEntityId = scope.EntityId,
            TargetKey = scope.TargetKey,
            AutoRefreshEnabled = true,
            UpdatedAt = UtcNow(),
        };
        _context.SyncCursors.Add(cursor);
        return cursor;
    }

    private async Task FinishFailureAsync(
        SyncRun run,
        string failureKind,
        string errorCode,
        CancellationToken cancellationToken,
        TimeSpan? retryAfter = null)
    {
        run.Status = SyncRunStatuses.Failed;
        run.FinishedAt = UtcNow();
        run.FailureKind = failureKind;
        run.ErrorCode = errorCode;
        run.RetryAfterAt = retryAfter.HasValue ? UtcNow().Add(retryAfter.Value) : null;
        var cursor = await _context.SyncCursors.FirstOrDefaultAsync(existing =>
            existing.OwnerUserId == run.OwnerUserId
            && existing.ScopeKey == run.ScopeKey
            && existing.SourceProvider == run.SourceProvider
            && existing.SyncType == run.SyncType
            && existing.TargetKey == run.TargetKey,
            cancellationToken);
        if (cursor != null)
        {
            cursor.LastAttemptAt = UtcNow();
            cursor.ConsecutiveFailures++;
            cursor.UpdatedAt = UtcNow();
        }
        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task FinishCancelledAsync(SyncRun run)
    {
        _context.ChangeTracker.Clear();
        var now = UtcNow();
        await _context.SyncRuns
            .Where(existing => existing.Id == run.Id
                && (existing.Status == SyncRunStatuses.Running || existing.Status == SyncRunStatuses.Queued))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(existing => existing.Status, SyncRunStatuses.Cancelled)
                .SetProperty(existing => existing.FinishedAt, now)
                .SetProperty(existing => existing.ErrorCode, "sync_cancelled"), CancellationToken.None);
        run.Status = SyncRunStatuses.Cancelled;
        run.FinishedAt = now;
        run.ErrorCode = "sync_cancelled";
    }

    private async Task FinishUnexpectedFailureAsync(SyncRun run)
    {
        _context.ChangeTracker.Clear();
        var now = UtcNow();
        await _context.SyncRuns
            .Where(existing => existing.Id == run.Id
                && (existing.Status == SyncRunStatuses.Running || existing.Status == SyncRunStatuses.Queued))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(existing => existing.Status, SyncRunStatuses.Failed)
                .SetProperty(existing => existing.FinishedAt, now)
                .SetProperty(existing => existing.FailureKind, SyncFailureKinds.ProviderUnavailable)
                .SetProperty(existing => existing.ErrorCode, "sync_internal_error"), CancellationToken.None);
        run.Status = SyncRunStatuses.Failed;
        run.FinishedAt = now;
        run.FailureKind = SyncFailureKinds.ProviderUnavailable;
        run.ErrorCode = "sync_internal_error";
    }

    private async Task FinishAbandonedAsync(SyncRun run, DateTime now, CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        await _context.SyncRuns
            .Where(existing => existing.Id == run.Id && existing.Status == SyncRunStatuses.Running)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(existing => existing.Status, SyncRunStatuses.Abandoned)
                .SetProperty(existing => existing.FinishedAt, now)
                .SetProperty(existing => existing.ErrorCode, "sync_lease_expired"), cancellationToken);
        run.Status = SyncRunStatuses.Abandoned;
        run.FinishedAt = now;
        run.ErrorCode = "sync_lease_expired";
    }

    private async Task AbandonExpiredRunsAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string targetKey,
        DateTime now,
        CancellationToken cancellationToken) =>
        await _context.SyncRuns
            .Where(run => run.OwnerUserId == ownerUserId
                && run.SourceProvider == provider
                && run.SyncType == syncType
                && run.TargetKey == targetKey
                && run.Status == SyncRunStatuses.Running
                && run.LeaseExpiresAt <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.Status, SyncRunStatuses.Abandoned)
                .SetProperty(run => run.FinishedAt, now)
                .SetProperty(run => run.ErrorCode, "sync_lease_expired"), cancellationToken);

    private async Task RecoverExpiredRunAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string targetKey,
        DateTime now,
        CancellationToken cancellationToken) =>
        await _context.SyncRuns
            .Where(run => run.OwnerUserId == ownerUserId
                && run.SourceProvider == provider
                && run.SyncType == syncType
                && run.TargetKey == targetKey
                && run.Status == SyncRunStatuses.Running
                && run.LeaseExpiresAt <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.Status, SyncRunStatuses.Abandoned)
                .SetProperty(run => run.FinishedAt, now)
                .SetProperty(run => run.ErrorCode, "sync_lease_expired"), cancellationToken);

    private Task<bool> OwnsActiveLeaseAsync(Guid runId, DateTime now, CancellationToken cancellationToken) =>
        _context.SyncRuns.AnyAsync(run => run.Id == runId
            && run.Status == SyncRunStatuses.Running
            && run.LeaseExpiresAt > now,
            cancellationToken);

    private Task<bool> IsCancellationRequestedAsync(Guid runId, CancellationToken cancellationToken) =>
        _context.SyncRuns.AnyAsync(run => run.Id == runId && run.CancellationRequestedAt != null, cancellationToken);

    private async Task<Guid?> FindActiveRunIdAsync(
        Guid ownerUserId,
        string provider,
        string syncType,
        string targetKey,
        CancellationToken cancellationToken) =>
        await _context.SyncRuns
            .Where(run => run.OwnerUserId == ownerUserId
                && run.SourceProvider == provider
                && run.SyncType == syncType
                && run.TargetKey == targetKey
                && (run.Status == SyncRunStatuses.Queued || run.Status == SyncRunStatuses.Running))
            .Select(run => (Guid?)run.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private static bool TryValidateItems(
        IReadOnlyList<SyncProviderItem> items,
        out IReadOnlyList<SyncProviderItem> normalizedItems)
    {
        normalizedItems = [];
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var valid = new List<SyncProviderItem>(items.Count);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.EntityType)
                || string.IsNullOrWhiteSpace(item.EntityId)
                || string.IsNullOrWhiteSpace(item.Namespace)
                || string.IsNullOrWhiteSpace(item.Locale)
                || string.IsNullOrWhiteSpace(item.LicenseOrPolicy)) return false;
            if (item.SourceUrl != null
                && (!Uri.TryCreate(item.SourceUrl, UriKind.Absolute, out var sourceUri)
                    || sourceUri.Scheme != Uri.UriSchemeHttps)) return false;
            if (item.Media != null && item.Media.Any(media =>
                !Uri.TryCreate(media.Url, UriKind.Absolute, out var mediaUri)
                || mediaUri.Scheme != Uri.UriSchemeHttps)) return false;
            try
            {
                using var document = JsonDocument.Parse(item.NormalizedJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
            }
            catch (JsonException)
            {
                return false;
            }

            var normalized = item with
            {
                EntityType = Normalize(item.EntityType),
                EntityId = item.EntityId.Trim(),
                Namespace = Normalize(item.Namespace),
                Locale = item.Locale.Trim(),
                LicenseOrPolicy = item.LicenseOrPolicy.Trim(),
            };
            if (!keys.Add(BuildRecordKey(normalized))) return false;
            valid.Add(normalized);
        }
        normalizedItems = valid;
        return true;
    }

    private static IReadOnlyList<string> GetChangedPaths(string previousJson, string currentJson)
    {
        if (string.IsNullOrWhiteSpace(previousJson) || previousJson == "{}") return ["/"];
        try
        {
            var previous = JsonNode.Parse(previousJson) as JsonObject;
            var current = JsonNode.Parse(currentJson) as JsonObject;
            if (previous == null || current == null) return ["/"];
            var keys = previous.Select(property => property.Key)
                .Concat(current.Select(property => property.Key))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(key => key, StringComparer.Ordinal);
            return keys.Where(key => !JsonNode.DeepEquals(previous[key], current[key]))
                .Select(key => $"/{key.Replace("~", "~0").Replace("/", "~1")}")
                .ToList();
        }
        catch (JsonException)
        {
            return ["/"];
        }
    }

    private static IReadOnlyList<string> ParseChangedPaths(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static bool ShouldRetry(string? failureKind) => failureKind is
        SyncFailureKinds.RateLimited
        or SyncFailureKinds.Timeout
        or SyncFailureKinds.ServerError
        or SyncFailureKinds.ProviderUnavailable;

    private TimeSpan GetRetryDelay(int attempt, TimeSpan? retryAfter)
    {
        var baseDelay = Math.Max(0, _settings.BaseRetryDelayMilliseconds);
        var exponential = baseDelay * (1 << Math.Min(attempt - 1, 4));
        var jitter = baseDelay == 0 ? 0 : RandomNumberGenerator.GetInt32(0, Math.Max(1, baseDelay / 2));
        var calculated = TimeSpan.FromMilliseconds(exponential + jitter);
        var requested = retryAfter ?? TimeSpan.Zero;
        return requested > calculated ? requested : calculated;
    }

    private static bool TryNormalizeScope(RefreshScopeRequest? request, out NormalizedScope scope)
    {
        var kind = Normalize(request?.Kind ?? SyncTargetKinds.Catalog);
        var entityType = string.IsNullOrWhiteSpace(request?.EntityType) ? null : Normalize(request.EntityType);
        var entityId = string.IsNullOrWhiteSpace(request?.EntityId) ? null : request.EntityId!.Trim();
        if (kind == SyncTargetKinds.Catalog && (entityType != null || entityId != null)
            || kind == SyncTargetKinds.Category && (entityType == null || entityId != null)
            || kind == SyncTargetKinds.Entity && (entityType == null || entityId == null)
            || kind is not (SyncTargetKinds.Catalog or SyncTargetKinds.Category or SyncTargetKinds.Entity))
        {
            scope = new NormalizedScope(string.Empty, null, null, string.Empty);
            return false;
        }
        var targetKey = kind switch
        {
            SyncTargetKinds.Catalog => SyncTargetKinds.Catalog,
            SyncTargetKinds.Category => $"category:{entityType}",
            _ => $"entity:{entityType}:{entityId}",
        };
        scope = new NormalizedScope(kind, entityType, entityId, targetKey);
        return true;
    }

    private static string BuildScopeKey(Guid ownerUserId) => $"user:{ownerUserId:N}";

    private static string BuildRecordKey(SourceRecord record) =>
        $"{record.SourceEntityType}\u001f{record.SourceEntityId}\u001f{record.Namespace}\u001f{record.Locale}";

    private static string BuildRecordKey(SyncProviderItem item) =>
        $"{item.EntityType}\u001f{item.EntityId}\u001f{item.Namespace}\u001f{item.Locale}";

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? string.Empty;

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private static SyncRunResponse ToResponse(SyncRun run) => new(
        run.Id,
        run.SourceProvider,
        run.SyncType,
        run.Status,
        run.RequestedAt,
        run.StartedAt,
        run.FinishedAt,
        run.ItemsRead,
        run.ItemsCreated,
        run.ItemsUpdated,
        run.ItemsSkipped,
        run.AttemptCount,
        run.FailureKind,
        run.ErrorCode,
        run.RetryAfterAt,
        run.LastSuccessAt,
        run.TargetKind,
        run.TargetEntityType,
        run.TargetEntityId,
        run.TargetKey,
        run.Trigger,
        run.ProgressTotal,
        run.ProgressCompleted,
        run.CancellationRequestedAt);

    private static SyncScheduleResponse ToScheduleResponse(SyncSchedule schedule) => new(
        schedule.Id,
        schedule.SourceProvider,
        schedule.SyncType,
        schedule.TargetKey,
        schedule.Enabled,
        schedule.IntervalMinutes,
        schedule.LeadMinutes,
        schedule.LastRunAt,
        schedule.NextRunAt);

    private sealed record NormalizedScope(string Kind, string? EntityType, string? EntityId, string TargetKey);
}
