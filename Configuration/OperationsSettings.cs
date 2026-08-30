namespace WarcraftArchive.Api.Configuration;

public sealed class OperationsSettings
{
    public const string SectionName = "Operations";
    public string BackupDirectory { get; set; } = "/data/backups";
    public int BackupRetentionCount { get; set; } = 7;
    public int BackupIntervalHours { get; set; } = 24;
}
