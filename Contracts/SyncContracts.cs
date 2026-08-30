using System.Text.Json;

namespace WarcraftArchive.Api.Contracts;

public sealed record RefreshScopeRequest(
    string Kind = "catalog",
    string? EntityType = null,
    string? EntityId = null);

public sealed record StartSyncRequest(
    string Provider = "fixture",
    string SyncType = "metadata",
    string? FixtureScenario = null,
    RefreshScopeRequest? Scope = null);

public sealed record SyncRunResponse(
    Guid Id,
    string Provider,
    string SyncType,
    string Status,
    DateTime RequestedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    int ItemsRead,
    int ItemsCreated,
    int ItemsUpdated,
    int ItemsSkipped,
    int AttemptCount,
    string? FailureKind,
    string? ErrorCode,
    DateTime? RetryAfterAt,
    DateTime? LastSuccessAt,
    string TargetKind,
    string? TargetEntityType,
    string? TargetEntityId,
    string TargetKey,
    string Trigger,
    int ProgressTotal,
    int ProgressCompleted,
    DateTime? CancellationRequestedAt);

public sealed record SyncStatusResponse(
    string Provider,
    string SyncType,
    string TargetKey,
    bool CanStart,
    string Freshness,
    int ValidRecords,
    int ExpiredRecords,
    int MediaAssets,
    DateTime? LastSuccessfulAt,
    DateTime? NextExpiresAt,
    SyncRunResponse? ActiveRun,
    SyncRunResponse? LatestRun);

public sealed record SyncStartResult(
    SyncRunResponse? Run,
    string? Error,
    Guid? ActiveRunId = null);

public sealed record PurgeExpiredResponse(int PurgedRecords);

public sealed record QueueSyncResponse(Guid RunId, string Status);

public sealed record SyncRevisionSummaryResponse(
    int RevisionNumber,
    string PayloadHash,
    IReadOnlyList<string> ChangedPaths,
    DateTime FetchedAt);

public sealed record SyncRevisionDetailResponse(
    int RevisionNumber,
    JsonElement Payload,
    string PayloadHash,
    IReadOnlyList<string> ChangedPaths,
    DateTime FetchedAt);

public sealed record SyncScheduleRequest(
    string Provider = "fixture",
    string SyncType = "metadata",
    RefreshScopeRequest? Scope = null,
    bool Enabled = true,
    int IntervalMinutes = 1440,
    int LeadMinutes = 60);

public sealed record SyncScheduleResponse(
    Guid Id,
    string Provider,
    string SyncType,
    string TargetKey,
    bool Enabled,
    int IntervalMinutes,
    int LeadMinutes,
    DateTime? LastRunAt,
    DateTime NextRunAt);

public sealed record CreateOwnerExportResponse(
    Guid Id,
    string Status,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    long ByteLength,
    string ContentHash);

public sealed record ExternalPurgeRequest(
    string Provider = "fixture",
    string SyncType = "metadata",
    RefreshScopeRequest? Scope = null,
    Guid OwnerDataExportId = default,
    bool Confirm = false);

public sealed record MediaIngestResponse(
    Guid Id,
    string Status,
    string ContentType,
    long ByteLength,
    DateTime FetchedAt,
    DateTime ExpiresAt);
