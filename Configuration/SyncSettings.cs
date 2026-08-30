namespace WarcraftArchive.Api.Configuration;

public sealed class SyncSettings
{
    public const string SectionName = "Sync";

    public int MaxAttempts { get; set; } = 3;
    public int BaseRetryDelayMilliseconds { get; set; } = 100;
    public int LeaseMinutes { get; set; } = 5;
    public int RetentionDays { get; set; } = 30;
    public int RevalidationIntervalMinutes { get; set; } = 1440;
    public int WorkerPollMilliseconds { get; set; } = 1000;
    public int MaintenanceIntervalMinutes { get; set; } = 5;
    public int MaxDueCursorsPerPass { get; set; } = 20;
    public int MediaMaxBytes { get; set; } = 10 * 1024 * 1024;
    public int ExportRetentionDays { get; set; } = 7;
}
