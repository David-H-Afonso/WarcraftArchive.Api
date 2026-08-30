namespace WarcraftArchive.Api.Domain.Entities.Goals;

public sealed class Goal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ScopeType { get; set; } = "character";
    public Guid? PreferredCharacterId { get; set; }
    public Guid? CharacterGroupId { get; set; }
    public int Priority { get; set; } = 3;
    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<GoalStep> Steps { get; set; } = [];
}
