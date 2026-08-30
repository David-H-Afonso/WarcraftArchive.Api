namespace WarcraftArchive.Api.Application.Interfaces;

public interface IProviderHttpClient
{
    Task<ProviderHttpResult> GetAsync(
        string provider,
        Uri uri,
        string? etag = null,
        DateTimeOffset? lastModified = null,
        CancellationToken cancellationToken = default);
}

public sealed record ProviderHttpResult(
    string Kind,
    int StatusCode,
    byte[]? Body,
    string? ContentType,
    string? ETag,
    DateTimeOffset? LastModified,
    TimeSpan? RetryAfter,
    string? FailureKind,
    string? ErrorCode)
{
    public bool IsSuccess => Kind == "success";
    public bool IsNotModified => Kind == "not_modified";

    public static ProviderHttpResult Success(
        int statusCode,
        byte[] body,
        string? contentType,
        string? etag,
        DateTimeOffset? lastModified) =>
        new("success", statusCode, body, contentType, etag, lastModified, null, null, null);

    public static ProviderHttpResult NotModified(
        string? etag,
        DateTimeOffset? lastModified) =>
        new("not_modified", 304, [], null, etag, lastModified, null, null, null);

    public static ProviderHttpResult Failure(
        string failureKind,
        string errorCode,
        int statusCode = 0,
        TimeSpan? retryAfter = null) =>
        new("failure", statusCode, null, null, null, null, retryAfter, failureKind, errorCode);
}
