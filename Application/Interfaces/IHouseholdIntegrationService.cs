using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public static class HouseholdScopes
{
    public const string ProfileRead = "profile.read";
    public const string DashboardRead = "dashboard.read";
    public const string TrackingStatusWrite = "tracking.status.write";

    public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
    {
        ProfileRead,
        DashboardRead,
        TrackingStatusWrite,
    };
}

public sealed record HouseholdAccessAuthentication(
    Guid ConnectionId,
    Guid UserId,
    string DisplayName,
    IReadOnlySet<string> Scopes);

public sealed record HouseholdAuthorizationResult(string? RedirectUrl, string? Error);

public sealed record HouseholdTokenResult(HouseholdTokenResponse? Response, string? Error);

public interface IHouseholdIntegrationService
{
    Task<HouseholdAuthorizationResult> AuthorizeAsync(
        Guid userId,
        HouseholdAuthorizeRequest request,
        CancellationToken cancellationToken = default);

    Task<HouseholdTokenResult> TokenAsync(
        HouseholdTokenRequest request,
        CancellationToken cancellationToken = default);

    Task RevokeAsync(
        HouseholdRevokeRequest request,
        CancellationToken cancellationToken = default);

    Task<HouseholdAccessAuthentication?> AuthenticateAccessTokenAsync(
        string rawToken,
        string? requiredScope,
        CancellationToken cancellationToken = default);
}
