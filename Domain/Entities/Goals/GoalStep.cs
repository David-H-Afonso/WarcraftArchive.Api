namespace WarcraftArchive.Api.Domain.Entities.Goals;

public sealed class GoalStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GoalId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public string Status { get; set; } = "available";
    public string? CompletionMode { get; set; }
    public Guid? ResetRuleId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Goal Goal { get; set; } = null!;
    public ResetRule? ResetRule { get; set; }
    public ICollection<Requirement> Requirements { get; set; } = [];
    public ICollection<Activity> Activities { get; set; } = [];
}
