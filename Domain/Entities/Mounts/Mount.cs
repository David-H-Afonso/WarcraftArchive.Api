namespace WarcraftArchive.Api.Domain.Entities.Mounts;

public sealed class Mount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CatalogEntryId { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? IconUrl { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<MountSource> Sources { get; set; } = [];
    public ICollection<MountOwnership> Ownerships { get; set; } = [];
}
