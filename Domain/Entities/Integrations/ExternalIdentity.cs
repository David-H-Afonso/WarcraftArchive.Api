namespace WarcraftArchive.Api.Domain.Entities.Integrations;

public sealed class ExternalIdentity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConnectionId { get; set; }
    public Guid? WowAccountId { get; set; }
    public Guid? CharacterId { get; set; }
    public string EntityType { get; set; } = "character";
    public string ExternalId { get; set; } = string.Empty;
    public string? CanonicalUrl { get; set; }
    public string? DisplayName { get; set; }
    public string? RealmSlug { get; set; }
    public string? Faction { get; set; }
    public string? ClassName { get; set; }
    public string? RaceName { get; set; }
    public int? Level { get; set; }
    public string Status { get; set; } = "active";
    public DateTime LastSeenAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public BattleNetConnection Connection { get; set; } = null!;
    public WowAccount? WowAccount { get; set; }
    public WarcraftArchive.Api.Domain.Entities.Warcraft.Character? Character { get; set; }
}
