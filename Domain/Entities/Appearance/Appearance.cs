namespace WarcraftArchive.Api.Domain.Entities.Appearance;

public sealed class Appearance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AppearanceSetId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Slot { get; set; } = string.Empty;
    public string? ArmorOrWeaponType { get; set; }
    public string? ClassRestriction { get; set; }
    public string? SpecRestriction { get; set; }
    public string? RaceRestriction { get; set; }
    public string? IconUrl { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public AppearanceSet AppearanceSet { get; set; } = null!;
    public ICollection<AppearanceSource> Sources { get; set; } = [];
    public ICollection<AppearanceOwnership> Ownerships { get; set; } = [];
}
