namespace WarcraftArchive.Api.Domain.Entities.Goals;

public sealed class Activity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GoalStepId { get; set; }
    public Guid? CharacterId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int Priority { get; set; } = 3;
    public string Status { get; set; } = "available";
    public string? ResetFrequency { get; set; }
    public string? SourceType { get; set; }
    public string? SourceId { get; set; }
    public DateTime? NextResetAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public GoalStep GoalStep { get; set; } = null!;
    public ICollection<ActivityCompletion> Completions { get; set; } = [];
}
