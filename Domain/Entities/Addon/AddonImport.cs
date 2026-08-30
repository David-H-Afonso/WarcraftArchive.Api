namespace WarcraftArchive.Api.Domain.Entities.Addon;

public sealed class AddonImport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string ImportFingerprint { get; set; } = string.Empty;
    public string AddonVersion { get; set; } = string.Empty;
    public int GameBuild { get; set; }
    public string Locale { get; set; } = string.Empty;
    public string CharacterExternalId { get; set; } = string.Empty;
    public DateTime ExportedAt { get; set; }
    public DateTime ImportedAt { get; set; }
    public int EventCount { get; set; }
    public string Status { get; set; } = "accepted";
    public ICollection<AddonObservation> Observations { get; set; } = [];
}

public sealed class AddonObservation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AddonImportId { get; set; }
    public Guid OwnerUserId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;
    public string? ValueJson { get; set; }
    public DateTime ObservedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public AddonImport AddonImport { get; set; } = null!;
}
