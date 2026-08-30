namespace WarcraftArchive.Api.Domain.Entities.Appearance;

public sealed class AppearanceSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AppearanceId { get; set; }
    public string SourceType { get; set; } = "item";
    public string Name { get; set; } = string.Empty;
    public string? ItemExternalId { get; set; }
    public string? Difficulty { get; set; }
    public string? BossName { get; set; }
    public Guid? MountSourceId { get; set; }
    public DateTime CreatedAt { get; set; }

    public Appearance Appearance { get; set; } = null!;
}
