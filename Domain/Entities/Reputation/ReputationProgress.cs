namespace WarcraftArchive.Api.Domain.Entities.Reputation;

public sealed class ReputationProgress
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReputationTrackId { get; set; }
    public Guid OwnerUserId { get; set; }
    public int CurrentPoints { get; set; }
    public int CurrentLevel { get; set; }
    public string Source { get; set; } = "manual";
    public DateTime ObservedAt { get; set; }
    public string? Note { get; set; }
    public ReputationTrack ReputationTrack { get; set; } = null!;
}
