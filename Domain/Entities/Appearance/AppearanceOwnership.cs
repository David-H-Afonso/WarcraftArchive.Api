namespace WarcraftArchive.Api.Domain.Entities.Appearance;

public sealed class AppearanceOwnership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AppearanceId { get; set; }
    public Guid OwnerUserId { get; set; }
    public Guid? CharacterId { get; set; }
    public bool IsCollected { get; set; }
    public bool IsUsable { get; set; }
    public string Source { get; set; } = "manual";
    public DateTime ObservedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    public Appearance Appearance { get; set; } = null!;
}
