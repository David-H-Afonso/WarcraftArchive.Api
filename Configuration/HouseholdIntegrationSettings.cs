namespace WarcraftArchive.Api.Configuration;

public sealed class HouseholdIntegrationSettings
{
    public const string SectionName = "HouseholdIntegration";

    public string ClientId { get; set; } = "household";
    public List<string> RedirectUris { get; set; } = [];
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
    public int AuthorizationCodeMinutes { get; set; } = 5;
}
