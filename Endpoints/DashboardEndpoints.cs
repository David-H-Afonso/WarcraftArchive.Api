using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Application.Interfaces;

namespace WarcraftArchive.Api.Endpoints;

public static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/dashboard").WithTags("Dashboard").RequireAuthorization();

        group.MapGet("/weekly", async (
            IDashboardService service,
            IHouseholdIntegrationService householdIntegration,
            HttpContext ctx,
            CancellationToken cancellationToken) =>
        {
            var rawBearerToken = HouseholdIntegrationEndpoints.GetBearerToken(ctx);
            if (rawBearerToken?.StartsWith("wai_", StringComparison.Ordinal) == true)
            {
                var integrationAuthentication = await householdIntegration.AuthenticateAccessTokenAsync(
                    rawBearerToken,
                    HouseholdScopes.DashboardRead,
                    cancellationToken);
                if (integrationAuthentication is null)
                    return Results.Unauthorized();

                return Results.Ok(await service.GetWeeklyAsync(integrationAuthentication.UserId, cancellationToken));
            }

            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetWeeklyAsync(userId.Value, cancellationToken));
        }).AllowAnonymous()
         .WithName("GetWeeklyDashboard")
         .WithSummary("Aggregated summary of Weekly trackings grouped by status — ideal for home screen");
        app.MapGet("/dashboard/quick-status", async (
            IDashboardService service,
            IHouseholdIntegrationService householdIntegration,
            HttpContext ctx,
            CancellationToken cancellationToken) =>
        {
            var rawBearerToken = HouseholdIntegrationEndpoints.GetBearerToken(ctx);
            if (rawBearerToken?.StartsWith("wai_", StringComparison.Ordinal) == true)
            {
                var integrationAuthentication = await householdIntegration.AuthenticateAccessTokenAsync(
                    rawBearerToken,
                    null,
                    cancellationToken);
                if (integrationAuthentication is null)
                    return Results.Unauthorized();
                if (!integrationAuthentication.Scopes.Contains(HouseholdScopes.DashboardRead))
                    return Results.Forbid();

                return Results.Ok(await service.GetQuickStatusAsync(integrationAuthentication.UserId, cancellationToken));
            }

            var userId = ctx.GetUserId();
            if (userId is null)
                return Results.Unauthorized();

            return Results.Ok(await service.GetQuickStatusAsync(userId.Value, cancellationToken));
        })
        .AllowAnonymous()
        .WithTags("Dashboard")
        .WithName("GetQuickStatusDashboard")
        .WithSummary("Lightweight owner-scoped status summary for the Household integration");
     }
}
