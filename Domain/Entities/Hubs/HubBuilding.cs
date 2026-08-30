namespace WarcraftArchive.Api.Domain.Entities.Hubs;

public sealed class HubBuilding
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CharacterHubId { get; set; }
    public string BuildingType { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Level { get; set; }
    public bool IsActive { get; set; } = true;
    public CharacterHub CharacterHub { get; set; } = null!;
}
