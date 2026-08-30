namespace WarcraftArchive.Api.Domain.Entities.Mounts;

public sealed class Attempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public Guid MountSourceId { get; set; }
    public Guid? CharacterId { get; set; }
    public DateTime AttemptedAt { get; set; }
    public string Source { get; set; } = "manual";
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }

    public MountSource MountSource { get; set; } = null!;
}
