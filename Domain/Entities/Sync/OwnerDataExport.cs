using WarcraftArchive.Api.Domain.Entities.Auth;

namespace WarcraftArchive.Api.Domain.Entities.Sync;

public sealed class OwnerDataExport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string Status { get; set; } = "ready";
    public string StorageKey { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public long ByteLength { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }

    public User OwnerUser { get; set; } = null!;
}
