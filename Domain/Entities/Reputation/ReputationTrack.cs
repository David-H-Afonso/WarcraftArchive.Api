namespace WarcraftArchive.Api.Domain.Entities.Reputation;

public sealed class ReputationTrack
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public Guid FactionId { get; set; }
    public string ProgressType { get; set; } = "classic";
    public string ScopeType { get; set; } = "character";
    public Guid? CharacterId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int CurrentPoints { get; set; }
    public int TargetPoints { get; set; }
    public int CurrentLevel { get; set; }
    public int TargetLevel { get; set; }
    public int? ParagonThreshold { get; set; }
    public bool IsTracked { get; set; } = true;
    public DateTime UpdatedAt { get; set; }

    public Faction Faction { get; set; } = null!;
    public ICollection<ReputationProgress> Progress { get; set; } = [];
    public ICollection<ReputationSource> Sources { get; set; } = [];
    public ICollection<ReputationReward> Rewards { get; set; } = [];
}
