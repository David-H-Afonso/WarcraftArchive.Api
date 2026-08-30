namespace WarcraftArchive.Api.Domain.Entities.Hubs;

public sealed class HubChampion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CharacterHubId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Level { get; set; }
    public string Status { get; set; } = "active";
    public CharacterHub CharacterHub { get; set; } = null!;
}
