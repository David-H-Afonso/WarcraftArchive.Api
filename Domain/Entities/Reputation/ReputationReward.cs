namespace WarcraftArchive.Api.Domain.Entities.Reputation;

public sealed class ReputationReward
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReputationTrackId { get; set; }
    public string RewardType { get; set; } = "mount";
    public Guid? ReferenceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int RequiredLevel { get; set; }
    public bool IsClaimed { get; set; }
    public ReputationTrack ReputationTrack { get; set; } = null!;
}
