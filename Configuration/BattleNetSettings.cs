namespace WarcraftArchive.Api.Configuration;

public sealed class BattleNetSettings
{
    public const string SectionName = "BattleNet";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public string ProbeRedirectUri { get; set; } = string.Empty;
    public List<string> RedirectUris { get; set; } = [];
    public string Region { get; set; } = "us";
    public string Locale { get; set; } = "en_US";
    public int StateLifetimeMinutes { get; set; } = 10;
    public string DataProtectionKeyPath { get; set; } = "/data/keys/battlenet";
    public string FrontendUrl { get; set; } = "http://localhost:5173";
}
