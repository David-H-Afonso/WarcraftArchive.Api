using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class AddonEndpoints
{
    public static void MapAddonEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/addon").WithTags("Addon").RequireAuthorization();
        group.MapPost("/imports", async (AddonImportRequest request, IAddonImportService service, HttpContext context, CancellationToken token) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.ImportAsync(userId.Value, request, token);
            return result.Response == null ? Results.BadRequest(new { error = result.Error }) : Results.Ok(result.Response);
        });
        group.MapGet("/imports", async (IAddonImportService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId ? Results.Ok(await service.GetImportsAsync(userId, token)) : Results.Unauthorized());
    }
}
