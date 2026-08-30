namespace WarcraftArchive.Api.Domain.Entities.Goals;

public sealed class Requirement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GoalStepId { get; set; }
    public string GroupKey { get; set; } = "default";
    public string Kind { get; set; } = string.Empty;
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public string? ReferenceValue { get; set; }
    public bool IsSatisfied { get; set; }
    public DateTime CreatedAt { get; set; }

    public GoalStep GoalStep { get; set; } = null!;
}
