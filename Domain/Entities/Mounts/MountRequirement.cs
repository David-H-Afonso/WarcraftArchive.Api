namespace WarcraftArchive.Api.Domain.Entities.Mounts;

public sealed class MountRequirement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MountSourceId { get; set; }
    public string Kind { get; set; } = "manual";
    public string Description { get; set; } = string.Empty;
    public Guid? ReferenceId { get; set; }
    public string? ReferenceValue { get; set; }
    public bool IsSatisfied { get; set; }

    public MountSource MountSource { get; set; } = null!;
}
