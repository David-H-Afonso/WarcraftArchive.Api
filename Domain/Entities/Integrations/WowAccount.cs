namespace WarcraftArchive.Api.Domain.Entities.Integrations;

public sealed class WowAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConnectionId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Region { get; set; } = "eu";
    public string Status { get; set; } = "active";
    public DateTime LastSeenAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public BattleNetConnection Connection { get; set; } = null!;
    public ICollection<ExternalIdentity> ExternalIdentities { get; set; } = [];
}
