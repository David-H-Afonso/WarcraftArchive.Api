using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Sync;

namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class SyncRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string ScopeKey { get; set; } = string.Empty;
    public string SourceProvider { get; set; } = string.Empty;
    public string SyncType { get; set; } = string.Empty;
    public string Status { get; set; } = SyncRunStatuses.Running;
    public DateTime RequestedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public DateTime? LeaseExpiresAt { get; set; }
    public DateTime? LastHeartbeatAt { get; set; }
    public DateTime? CancellationRequestedAt { get; set; }
    public string? ProviderScenario { get; set; }
    public string TargetKind { get; set; } = "catalog";
    public string? TargetEntityType { get; set; }
    public string? TargetEntityId { get; set; }
    public string TargetKey { get; set; } = "catalog";
    public string Trigger { get; set; } = "manual";
    public int ProgressTotal { get; set; }
    public int ProgressCompleted { get; set; }
    public int ItemsRead { get; set; }
    public int ItemsCreated { get; set; }
    public int ItemsUpdated { get; set; }
    public int ItemsSkipped { get; set; }
    public int AttemptCount { get; set; }
    public string? FailureKind { get; set; }
    public string? ErrorCode { get; set; }
    public DateTime? RetryAfterAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }

    public User OwnerUser { get; set; } = null!;
    public ICollection<SourceRecordRevision> SourceRecordRevisions { get; set; } = [];
}
