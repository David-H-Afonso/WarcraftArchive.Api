namespace WarcraftArchive.Api.Domain.Entities.Mounts;

public sealed class MountSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MountId { get; set; }
    public string Type { get; set; } = "boss";
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid? CharacterId { get; set; }
    public Guid? ReputationTrackId { get; set; }
    public string? ExternalId { get; set; }
    public double? DropRate { get; set; }
    public string? DropRateType { get; set; }
    public string? LicenseOrPolicy { get; set; }
    public string? ResetFrequency { get; set; }
    public DateTime? NextResetAt { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Mount Mount { get; set; } = null!;
    public ICollection<MountRequirement> Requirements { get; set; } = [];
    public ICollection<Attempt> Attempts { get; set; } = [];
}
