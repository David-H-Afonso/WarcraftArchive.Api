namespace WarcraftArchive.Api.Configuration;

public sealed class AddonSettings
{
    public const string SectionName = "Addon";
    public int MaxPayloadBytes { get; set; } = 2 * 1024 * 1024;
    public int MaxObservations { get; set; } = 5000;
    public int MaxGameBuild { get; set; } = 999999;
    public string CurrentSchemaVersion { get; set; } = "1";
}
