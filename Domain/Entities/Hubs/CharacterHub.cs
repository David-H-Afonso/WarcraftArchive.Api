namespace WarcraftArchive.Api.Domain.Entities.Hubs;

using WarcraftArchive.Api.Domain.Entities.Warcraft;

public sealed class CharacterHub
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public Guid CharacterId { get; set; }
    public string HubType { get; set; } = "garrison";
    public int Level { get; set; }
    public int ResourceAmount { get; set; }
    public DateTime? LastObservedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Character Character { get; set; } = null!;
    public ICollection<HubBuilding> Buildings { get; set; } = [];
    public ICollection<HubMission> Missions { get; set; } = [];
    public ICollection<HubWorkOrder> WorkOrders { get; set; } = [];
    public ICollection<HubChampion> Champions { get; set; } = [];
    public ICollection<HubAdvancement> Advancements { get; set; } = [];
}
