namespace WarcraftArchive.Api.Domain.Entities.Hubs;

public sealed class HubMission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CharacterHubId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "available";
    public DateTime? AvailableAt { get; set; }
    public DateTime? CompletesAt { get; set; }
    public CharacterHub CharacterHub { get; set; } = null!;
}
