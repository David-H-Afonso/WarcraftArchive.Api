namespace WarcraftArchive.Api.Domain.Entities.Mounts;

public sealed class MountCollectionRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public bool IsOwned { get; set; } = true;
    public DateTime ObservedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
