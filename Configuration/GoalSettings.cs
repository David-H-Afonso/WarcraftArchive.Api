namespace WarcraftArchive.Api.Configuration;

public sealed class GoalSettings
{
    public const string SectionName = "Goals";
    public string DefaultTimeZoneId { get; set; } = "UTC";
}
