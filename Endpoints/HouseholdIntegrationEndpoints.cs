using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class HouseholdIntegrationEndpoints
{
    public static void MapHouseholdIntegrationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/integrations/household/v1")
            .WithTags("Household Integration");

        group.MapPost("/authorize", async (
            HouseholdAuthorizeRequest request,
            IHouseholdIntegrationService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId is null)
                return Results.Unauthorized();

            var result = await service.AuthorizeAsync(userId.Value, request, cancellationToken);
            if (result.RedirectUrl is not null)
                return Results.Ok(new HouseholdAuthorizeResponse(result.RedirectUrl));

            return result.Error == "invalid_user"
                ? Results.Unauthorized()
                : Results.BadRequest(new HouseholdOAuthError(result.Error ?? "invalid_request"));
        })
        .RequireAuthorization()
        .RequireRateLimiting("household-authorize")
        .WithName("AuthorizeHouseholdConnection")
        .WithSummary("Approve or deny a Household connection using the normal user JWT");

        group.MapPost("/token", async (
            HouseholdTokenRequest request,
            IHouseholdIntegrationService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.TokenAsync(request, cancellationToken);
            return result.Response is not null
                ? Results.Ok(result.Response)
                : Results.BadRequest(new HouseholdOAuthError(result.Error ?? "invalid_request"));
        })
        .AllowAnonymous()
        .RequireRateLimiting("household-token")
        .WithName("ExchangeHouseholdToken")
        .WithSummary("Exchange a PKCE authorization code or rotate a Household refresh token");

        group.MapPost("/revoke", async (
            HouseholdRevokeRequest request,
            IHouseholdIntegrationService service,
            CancellationToken cancellationToken) =>
        {
            await service.RevokeAsync(request, cancellationToken);
            return Results.NoContent();
        })
        .AllowAnonymous()
        .RequireRateLimiting("household-token")
        .WithName("RevokeHouseholdConnection")
        .WithSummary("Idempotently revoke the connection identified by an integration token");

        group.MapGet("/me", async (
            IHouseholdIntegrationService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var rawToken = GetBearerToken(context);
            if (rawToken is null)
                return Results.Unauthorized();

            var authentication = await service.AuthenticateAccessTokenAsync(rawToken, null, cancellationToken);
            if (authentication is null)
                return Results.Unauthorized();
            if (!authentication.Scopes.Contains(HouseholdScopes.ProfileRead))
                return Results.Forbid();

            return Results.Ok(new HouseholdMeResponse(
                authentication.ConnectionId,
                new HouseholdAccountResponse(authentication.UserId, authentication.DisplayName),
                authentication.Scopes.Order(StringComparer.Ordinal).ToArray()));
        })
        .AllowAnonymous()
        .WithName("GetHouseholdConnectionIdentity")
        .WithSummary("Return the active source account and granted scopes for an integration access token");

        group.MapPatch("/trackings/{id:guid}/status", async (
            Guid id,
            UpdateHouseholdTrackingStatusRequest request,
            ITrackingService trackingService,
            IHouseholdIntegrationService integrationService,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var rawToken = GetBearerToken(context);
            if (rawToken is null)
                return Results.Unauthorized();

            var authentication = await integrationService.AuthenticateAccessTokenAsync(
                rawToken,
                null,
                cancellationToken);
            if (authentication is null)
                return Results.Unauthorized();
            if (!authentication.Scopes.Contains(HouseholdScopes.TrackingStatusWrite))
                return Results.Forbid();

            var (detail, error) = await trackingService.UpdateHouseholdStatusAsync(
                id,
                authentication.UserId,
                request,
                cancellationToken);
            if (detail is null && error is null)
                return Results.NotFound();
            if (error is not null)
                return Results.BadRequest(new { message = error });

            return Results.Ok(detail);
        })
        .AllowAnonymous()
        .WithName("UpdateHouseholdTrackingStatus")
        .WithSummary("Update only an owned tracking status using a scoped Household connection");
    }

    internal static string? GetBearerToken(HttpContext context)
    {
        var values = context.Request.Headers.Authorization;
        if (values.Count != 1)
            return null;

        var header = values[0];
        const string prefix = "Bearer ";
        if (header is null || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var token = header[prefix.Length..];
        return string.IsNullOrWhiteSpace(token) || token.Any(char.IsWhiteSpace) ? null : token;
    }
}
