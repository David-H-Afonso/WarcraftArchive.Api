using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using Microsoft.Extensions.Options;

namespace WarcraftArchive.Api.Endpoints;

public static class BattleNetEndpoints
{
    public static void MapBattleNetEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/integrations/battlenet")
            .WithTags("Battle.net")
            .RequireAuthorization();

        group.MapPost("/connect/start", async (
            string? redirectUri,
            IBattleNetService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.CreateAuthorizationAsync(userId.Value, redirectUri, cancellationToken);
            return result == null
                ? Results.BadRequest(new { error = "battle_net_not_configured_or_redirect_not_allowed" })
                : Results.Ok(result);
        }).RequireRateLimiting("battlenet-connect")
        .WithName("StartBattleNetConnection").WithSummary("Create a Battle.net Authorization Code URL with PKCE");

        group.MapGet("/callback", async (
            string? code,
            string? state,
            string? error,
            IBattleNetService service,
            IOptions<BattleNetSettings> settings,
            CancellationToken cancellationToken) =>
        {
            if (!string.IsNullOrWhiteSpace(error)) return Results.BadRequest(new { error = "authorization_denied" });
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
                return Results.BadRequest(new { error = "invalid_request" });
            var result = await service.CompleteAuthorizationAsync(code, state, cancellationToken);
            var resultCode = result.Connection != null
                ? "connected"
                : result.Error == "invalid_state" ? "invalid_state" : "provider_error";
            return Results.Redirect(BuildFrontendCallback(settings.Value.FrontendUrl, resultCode));
        }).AllowAnonymous().WithName("CompleteBattleNetConnection").WithSummary("Complete the Battle.net callback and import the roster");

        group.MapGet("/connection", async (
            IBattleNetService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.GetConnectionAsync(userId.Value, cancellationToken);
            return result == null ? Results.NotFound() : Results.Ok(result);
        }).WithName("GetBattleNetConnection").WithSummary("Get the current user's Battle.net connection and roster");

        group.MapPost("/connection/sync", async (
            IBattleNetService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.SyncRosterAsync(userId.Value, cancellationToken);
            if (result.Succeeded) return Results.Ok(result);
            if (result.Error == "not_connected") return Results.NotFound(new { error = result.Error });
            // This is an upstream Battle.net credential problem, not a local
            // WarcraftArchive session failure. Do not use 401 here: the frontend
            // treats 401 as an expired local login and logs the user out.
            if (result.Error is "needs_reconnect" or "token_rejected")
                return Results.Json(result, statusCode: StatusCodes.Status409Conflict);
            return Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable);
        }).RequireRateLimiting("battlenet-connect")
        .WithName("SyncBattleNetRoster").WithSummary("Refresh the local roster without blocking local data");

        group.MapPut("/connection/realms", async (
            BattleNetRealmsRequest request,
            IBattleNetService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.SetSelectedRealmsAsync(userId.Value, request.Realms, cancellationToken);
            return result == null ? Results.NotFound() : Results.Ok(result);
        }).WithName("SetBattleNetRealms").WithSummary("Choose which Battle.net realms are kept during roster refresh");

        group.MapDelete("/connection", async (
            IBattleNetService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            await service.DisconnectAsync(userId.Value, cancellationToken);
            return Results.NoContent();
        }).WithName("DisconnectBattleNet").WithSummary("Delete Battle.net credentials and detach external identities");
    }

    private static string BuildFrontendCallback(string configuredFrontendUrl, string result)
    {
        if (!Uri.TryCreate(configuredFrontendUrl, UriKind.Absolute, out var frontend)
            || (frontend.Scheme != Uri.UriSchemeHttps && frontend.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(frontend.Fragment))
            return "/";
        return $"{frontend.ToString().TrimEnd('/')}/#/integrations/battlenet?result={Uri.EscapeDataString(result)}";
    }
}
