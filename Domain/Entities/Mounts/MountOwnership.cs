namespace WarcraftArchive.Api.Domain.Entities.Mounts;

public sealed class MountOwnership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MountId { get; set; }
    public Guid OwnerUserId { get; set; }
    public Guid? CharacterId { get; set; }
    public string Source { get; set; } = "manual";
    public bool IsOwned { get; set; }
    public DateTime ObservedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Mount Mount { get; set; } = null!;
}
