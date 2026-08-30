namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class SyncSchedule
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
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 1440;
    public int LeadMinutes { get; set; } = 60;
    public DateTime? LastRunAt { get; set; }
    public DateTime NextRunAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
