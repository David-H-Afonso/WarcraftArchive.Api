namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class MediaBlob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ContentHash { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long ByteLength { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<MediaAsset> Assets { get; set; } = [];
}
