using WarcraftArchive.Api.Domain.Entities.Auth;

namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class SourceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string ScopeKey { get; set; } = string.Empty;
    public string SourceProvider { get; set; } = string.Empty;
    public string SyncType { get; set; } = "metadata";
    public string TargetKey { get; set; } = "catalog";
    public string SourceEntityType { get; set; } = string.Empty;
    public string SourceEntityId { get; set; } = string.Empty;
    public string? SourceUrl { get; set; }
    public string Namespace { get; set; } = string.Empty;
    public string Locale { get; set; } = string.Empty;
    public string? GameBuild { get; set; }
    public string PayloadHash { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public int CurrentRevisionNumber { get; set; }
    public string? ETag { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public DateTime FetchedAt { get; set; }
    public DateTime ValidatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string LicenseOrPolicy { get; set; } = string.Empty;
    public bool IsAvailable { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public User OwnerUser { get; set; } = null!;
    public ICollection<MediaAsset> MediaAssets { get; set; } = [];
    public ICollection<SourceRecordRevision> Revisions { get; set; } = [];
}
