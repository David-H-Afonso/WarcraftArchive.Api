using WarcraftArchive.Api.Domain.Entities.Auth;

namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class SyncCursor
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string ScopeKey { get; set; } = string.Empty;
    public string SourceProvider { get; set; } = string.Empty;
    public string SyncType { get; set; } = string.Empty;
    public string TargetKind { get; set; } = "catalog";
    public string? TargetEntityType { get; set; }
    public string? TargetEntityId { get; set; }
    public string TargetKey { get; set; } = "catalog";
    public string? CursorValue { get; set; }
    public string? ETag { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public DateTime? NextRefreshAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public int ConsecutiveFailures { get; set; }
    public bool AutoRefreshEnabled { get; set; } = true;
    public DateTime UpdatedAt { get; set; }

    public User OwnerUser { get; set; } = null!;
}
