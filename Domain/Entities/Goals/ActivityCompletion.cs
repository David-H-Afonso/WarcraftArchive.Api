namespace WarcraftArchive.Api.Domain.Entities.Goals;

public sealed class ActivityCompletion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ActivityId { get; set; }
    public Guid OwnerUserId { get; set; }
    public string Action { get; set; } = "done";
    public string? Note { get; set; }
    public DateTime CompletedAt { get; set; }
    public DateTime? UndoneAt { get; set; }

    public Activity Activity { get; set; } = null!;
}
