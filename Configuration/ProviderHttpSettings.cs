namespace WarcraftArchive.Api.Configuration;

public sealed class ProviderHttpSettings
{
    public const string SectionName = "ProviderHttp";

    public int MaxAttempts { get; set; } = 3;
    public int TimeoutSeconds { get; set; } = 30;
    public int BaseRetryDelayMilliseconds { get; set; } = 100;
    public int MaxInlineRetryDelaySeconds { get; set; } = 2;
    public int MaxResponseBytes { get; set; } = 10 * 1024 * 1024;
    public Dictionary<string, string[]> AllowedHosts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
