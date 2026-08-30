namespace WarcraftArchive.Api.Domain.Entities.Goals;

public sealed class ResetRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Frequency { get; set; } = "weekly";
    public string TimeZoneId { get; set; } = "Europe/Madrid";
    public int ResetWeekday { get; set; } = 2;
    public TimeSpan ResetTime { get; set; } = new(7, 0, 0);
    public DateTime CreatedAt { get; set; }
}
