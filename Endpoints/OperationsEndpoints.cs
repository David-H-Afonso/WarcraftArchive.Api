using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;

namespace WarcraftArchive.Api.Endpoints;

public static class OperationsEndpoints
{
    public static void MapOperationsEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/operations").WithTags("Operations").RequireAuthorization();
        group.MapPost("/backup", async (IOperationsService service, HttpContext context, CancellationToken token) =>
        {
            if (!context.IsAdmin()) return Results.Forbid();
            var result = await service.CreateBackupAsync(token);
            return result == null ? Results.Problem(statusCode: 503) : Results.Ok(result);
        });
        group.MapGet("/metrics", async (IOperationsService service, HttpContext context, CancellationToken token) =>
        {
            if (!context.IsAdmin()) return Results.Forbid();
            return Results.Ok(await service.GetMetricsAsync(token));
        });
    }
}
