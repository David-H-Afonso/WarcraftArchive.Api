namespace WarcraftArchive.Api.Configuration;

public sealed class MediaStorageSettings
{
    public const string SectionName = "MediaStorage";

    public string RootPath { get; set; } = "/data/storage";
    public int MaxBytes { get; set; } = 10 * 1024 * 1024;
}
