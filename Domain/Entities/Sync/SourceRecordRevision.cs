namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class SourceRecordRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceRecordId { get; set; }
    public Guid? SyncRunId { get; set; }
    public int RevisionNumber { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string PayloadHash { get; set; } = string.Empty;
    public string ChangedPathsJson { get; set; } = "[]";
    public DateTime FetchedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public SourceRecord SourceRecord { get; set; } = null!;
    public SyncRun? SyncRun { get; set; }
}
