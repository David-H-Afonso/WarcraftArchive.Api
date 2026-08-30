namespace WarcraftArchive.Api.Domain.Entities.Reputation;

public sealed class ReputationSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReputationTrackId { get; set; }
    public string Type { get; set; } = "daily";
    public string Name { get; set; } = string.Empty;
    public int Points { get; set; }
    public int? LimitPerDay { get; set; }
    public int? LimitPerWeek { get; set; }
    public int? MinimumLevel { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateTime? NextResetAt { get; set; }
    public ReputationTrack ReputationTrack { get; set; } = null!;
}
