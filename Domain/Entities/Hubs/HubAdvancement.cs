namespace WarcraftArchive.Api.Domain.Entities.Hubs;

public sealed class HubAdvancement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CharacterHubId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsUnlocked { get; set; }
    public CharacterHub CharacterHub { get; set; } = null!;
}
