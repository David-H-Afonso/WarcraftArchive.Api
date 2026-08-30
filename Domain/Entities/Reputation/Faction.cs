namespace WarcraftArchive.Api.Domain.Entities.Reputation;

public sealed class Faction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? IconUrl { get; set; }
    public string SourceProvider { get; set; } = "blizzard";
    public string Locale { get; set; } = "es_ES";
    public bool IsAvailable { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public ICollection<ReputationTrack> Tracks { get; set; } = [];
}
