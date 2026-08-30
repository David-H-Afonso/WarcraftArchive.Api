using WarcraftArchive.Api.Application.Interfaces;

namespace WarcraftArchive.Api.Endpoints;

public static class BattleNetProbeEndpoints
{
    public static void MapBattleNetProbeEndpoints(this WebApplication app)
    {
        app.MapGet("/api/integrations/battlenet/probe/start", (IBattleNetProbeService service) =>
        {
            try
            {
                return Results.Redirect(service.CreateAuthorizationUrl());
            }
            catch
            {
                return Results.Problem(
                    title: "Battle.net probe is not configured",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .AllowAnonymous()
        .WithTags("Battle.net Development Probe")
        .WithName("StartBattleNetDevelopmentProbe");

        app.MapGet("/api/integrations/battlenet/probe/status", (IBattleNetProbeService service) =>
        {
            var summary = service.GetLastSummary();
            return summary is null ? Results.NotFound() : Results.Ok(summary);
        })
        .AllowAnonymous()
        .WithTags("Battle.net Development Probe")
        .WithName("GetBattleNetDevelopmentProbeStatus");

        app.MapGet("/api/integrations/battlenet/probe/callback", async (
            string? code,
            string? state,
            string? error,
            IBattleNetProbeService service,
            CancellationToken cancellationToken) =>
        {
            if (!string.IsNullOrWhiteSpace(error))
                return Results.BadRequest(new { error = "authorization_denied" });
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
                return Results.BadRequest(new { error = "invalid_request" });

            var result = await service.CompleteAsync(code, state, cancellationToken);
            if (result.Summary is not null)
                return Results.Ok(result.Summary);

            return result.Error == "invalid_state"
                ? Results.BadRequest(new { error = result.Error })
                : Results.Json(new { error = result.Error ?? "provider_error" }, statusCode: StatusCodes.Status502BadGateway);
        })
        .AllowAnonymous()
        .WithTags("Battle.net Development Probe")
        .WithName("CompleteBattleNetDevelopmentProbe");
    }
}
