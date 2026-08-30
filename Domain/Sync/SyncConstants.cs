namespace WarcraftArchive.Api.Domain.Sync;

public static class SyncRunStatuses
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string NotModified = "not_modified";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
    public const string Abandoned = "abandoned";
}

public static class SyncTargetKinds
{
    public const string Catalog = "catalog";
    public const string Category = "category";
    public const string Entity = "entity";
}

public static class SyncTriggers
{
    public const string Manual = "manual";
    public const string Scheduled = "scheduled";
    public const string Maintenance = "maintenance";
}

public static class ExportStatuses
{
    public const string Ready = "ready";
    public const string Used = "used";
    public const string Failed = "failed";
}

public static class SyncFailureKinds
{
    public const string Unauthorized = "unauthorized";
    public const string NotFound = "not_found";
    public const string RateLimited = "rate_limited";
    public const string Timeout = "timeout";
    public const string ServerError = "server_error";
    public const string ProviderUnavailable = "provider_unavailable";
    public const string InvalidPayload = "invalid_payload";
    public const string PartialResponse = "partial_response";
}

public static class SyncProviderResultKinds
{
    public const string Success = "success";
    public const string NotModified = "not_modified";
    public const string Failure = "failure";
}
