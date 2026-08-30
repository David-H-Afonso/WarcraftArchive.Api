namespace WarcraftArchive.Api.Domain.Entities.Appearance;

public sealed class AppearanceSet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Expansion { get; set; }
    public string? ClassRestriction { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public ICollection<Appearance> Appearances { get; set; } = [];
}
