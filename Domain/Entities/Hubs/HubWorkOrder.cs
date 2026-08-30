namespace WarcraftArchive.Api.Domain.Entities.Hubs;

public sealed class HubWorkOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CharacterHubId { get; set; }
    public string OrderType { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public int Quantity { get; set; }
    public DateTime? CompletesAt { get; set; }
    public CharacterHub CharacterHub { get; set; } = null!;
}
