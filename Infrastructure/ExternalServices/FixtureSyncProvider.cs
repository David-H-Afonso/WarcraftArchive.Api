using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Sync;

namespace WarcraftArchive.Api.Infrastructure.ExternalServices;

public sealed class FixtureSyncProvider : ISyncProvider
{
    public string Name => "fixture";

    public bool Supports(string syncType) =>
        string.Equals(syncType, "metadata", StringComparison.OrdinalIgnoreCase);

    public Task<SyncProviderBatchResult> FetchAsync(
        SyncProviderRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var scenario = request.Scenario?.Trim().ToLowerInvariant() ?? "success";
        var items = BuildItems(scenario);
        if (request.Scope.Kind == SyncTargetKinds.Category &&
            !string.Equals(request.Scope.EntityType, "mount", StringComparison.OrdinalIgnoreCase))
            items = [];
        if (request.Scope.Kind == SyncTargetKinds.Entity)
        {
            items = items.Where(item => string.Equals(item.EntityId, request.Scope.EntityId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (items.Count == 0)
                return Task.FromResult(Failure(SyncFailureKinds.NotFound, "provider_not_found"));
        }

        var result = scenario switch
        {
            "not_modified" => SyncProviderBatchResult.Unchanged("fixture-cursor", "fixture-etag"),
            "unauthorized" => Failure(SyncFailureKinds.Unauthorized, "provider_unauthorized"),
            "not_found" => Failure(SyncFailureKinds.NotFound, "provider_not_found"),
            "rate_limited_once" when request.Attempt == 1 =>
                Failure(SyncFailureKinds.RateLimited, "provider_rate_limited", TimeSpan.Zero),
            "timeout_once" when request.Attempt == 1 => Failure(SyncFailureKinds.Timeout, "provider_timeout"),
            "server_error_once" when request.Attempt == 1 =>
                Failure(SyncFailureKinds.ServerError, "provider_server_error"),
            "unavailable" => Failure(SyncFailureKinds.ProviderUnavailable, "provider_unavailable"),
            "invalid_payload" => SuccessItems("not-json", "1", request.Scope, items),
            "partial" => Failure(SyncFailureKinds.PartialResponse, "provider_partial_response"),
            "changed" => SuccessItems("{\"kind\":\"mount\",\"version\":2}", "2", request.Scope, items),
            _ => SuccessItems("{\"kind\":\"mount\",\"version\":1}", "1", request.Scope, items),
        };

        return Task.FromResult(result);
    }

    private static List<SyncProviderItem> BuildItems(string scenario) =>
    [
        new SyncProviderItem(
            "mount",
            "fixture-mount-1",
            "static-eu",
            "es_ES",
            scenario == "changed" ? "{\"kind\":\"mount\",\"version\":2}" : "{\"kind\":\"mount\",\"version\":1}",
            "fixture-development-only",
            "https://example.invalid/mounts/fixture-mount-1",
            scenario == "changed" ? "2" : "1"),
        new SyncProviderItem(
            "mount",
            "fixture-mount-2",
            "static-eu",
            "es_ES",
            "{\"kind\":\"mount\",\"version\":1}",
            "fixture-development-only",
            "https://example.invalid/mounts/fixture-mount-2",
            "1"),
    ];

    private static SyncProviderBatchResult SuccessItems(
        string firstPayload,
        string gameBuild,
        RefreshScopeRequest scope,
        IReadOnlyList<SyncProviderItem> items) =>
        SyncProviderBatchResult.Success(
        items.Select((item, index) => index == 0 ? item with { NormalizedJson = firstPayload, GameBuild = gameBuild } : item).ToList(),
        "fixture-cursor",
        "fixture-etag");

    private static SyncProviderBatchResult Failure(
        string failureKind,
        string errorCode,
        TimeSpan? retryAfter = null) =>
        SyncProviderBatchResult.Failed(failureKind, errorCode, retryAfter);
}
