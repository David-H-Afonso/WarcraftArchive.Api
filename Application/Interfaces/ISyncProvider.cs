namespace WarcraftArchive.Api.Application.Interfaces;

using WarcraftArchive.Api.Contracts;

public interface ISyncProvider
{
    string Name { get; }

    bool Supports(string syncType);

    Task<SyncProviderBatchResult> FetchAsync(
        SyncProviderRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record SyncProviderRequest(
    Guid RunId,
    Guid OwnerUserId,
    string SyncType,
    RefreshScopeRequest Scope,
    string? Scenario,
    int Attempt,
    string? Cursor,
    string? ETag,
    DateTime? LastModifiedAt);

public sealed record SyncProviderItem(
    string EntityType,
    string EntityId,
    string Namespace,
    string Locale,
    string NormalizedJson,
    string LicenseOrPolicy,
    string? SourceUrl = null,
    string? GameBuild = null,
    IReadOnlyList<SyncProviderMedia>? Media = null);

public sealed record SyncProviderMedia(
    string Url,
    string Role = "primary");

public sealed record SyncProviderBatchResult(
    string Kind,
    IReadOnlyList<SyncProviderItem> Items,
    string? Cursor = null,
    string? ETag = null,
    DateTime? LastModifiedAt = null,
    string? FailureKind = null,
    string? ErrorCode = null,
    TimeSpan? RetryAfter = null,
    bool Complete = true)
{
    public static SyncProviderBatchResult Success(
        IReadOnlyList<SyncProviderItem> items,
        string? cursor = null,
        string? etag = null,
        DateTime? lastModifiedAt = null,
        bool complete = true) =>
        new("success", items, cursor, etag, lastModifiedAt, Complete: complete);

    public static SyncProviderBatchResult Unchanged(
        string? cursor = null,
        string? etag = null,
        DateTime? lastModifiedAt = null) =>
        new("not_modified", [], cursor, etag, lastModifiedAt, Complete: true);

    public static SyncProviderBatchResult Failed(
        string failureKind,
        string errorCode,
        TimeSpan? retryAfter = null) =>
        new("failure", [], FailureKind: failureKind, ErrorCode: errorCode, RetryAfter: retryAfter, Complete: false);
}
