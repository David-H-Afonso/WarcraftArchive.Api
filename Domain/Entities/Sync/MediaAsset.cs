namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class MediaAsset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceRecordId { get; set; }
    public Guid? MediaBlobId { get; set; }
    public string SourceUrl { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long ByteLength { get; set; }
    public DateTime FetchedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public string? ETag { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public string Role { get; set; } = "primary";
    public string Status { get; set; } = "pending";
    public string? ErrorCode { get; set; }
    public int AttemptCount { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? LeaseExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public SourceRecord SourceRecord { get; set; } = null!;
    public MediaBlob? MediaBlob { get; set; }
}
