namespace WarcraftArchive.Api.Application.Interfaces;

public interface IBlizzardGameDataClient
{
    Task<GameDataIndexPage?> GetIndexPageAsync(
        string entityType,
        string locale,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<GameDataDetail?> GetDetailAsync(
        string entityType,
        string externalId,
        string locale,
        CancellationToken cancellationToken = default);

    Task<GameDataMedia?> DownloadMediaAsync(
        Uri uri,
        CancellationToken cancellationToken = default);

    Task<string?> GetMediaUrlAsync(
        string entityType,
        string externalId,
        string locale,
        CancellationToken cancellationToken = default);
}

public sealed record GameDataIndexPage(
    IReadOnlyList<GameDataIndexItem> Items,
    int Page,
    int PageCount,
    bool Complete);

public sealed record GameDataIndexItem(
    string ExternalId,
    string Name,
    string? Href,
    string RawJson);

public sealed record GameDataDetail(
    string ExternalId,
    string Name,
    string? Description,
    string? IconUrl,
    string? SourceUrl,
    string? SourceType,
    string? SourceName,
    IReadOnlyList<string> Aliases,
    string RawJson);

public sealed record GameDataMedia(byte[] Body, string ContentType);
