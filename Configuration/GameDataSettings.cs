namespace WarcraftArchive.Api.Configuration;

public sealed class GameDataSettings
{
    public const string SectionName = "GameData";

    public string Region { get; set; } = "us";
    public string PrimaryLocale { get; set; } = "en_US";
    public string FallbackLocale { get; set; } = "es_MX";
    public int ClientTokenSkewSeconds { get; set; } = 60;
    public int MaxPagesPerSync { get; set; } = 1000;
    public int PageSize { get; set; } = 1000;
    public int RetentionDays { get; set; } = 30;
    public string[] EntityTypes { get; set; } = ["mount", "faction", "achievement"];
    public int MaxResponseBytes { get; set; } = 10 * 1024 * 1024;
}
