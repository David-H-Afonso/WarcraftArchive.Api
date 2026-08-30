using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class OwnerDataEndpoints
{
    public static void MapOwnerDataEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/data").WithTags("Owner data").RequireAuthorization();

        group.MapPost("/owner-exports", async (
            IUserDataExportService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.CreateAsync(userId.Value, cancellationToken);
            return result.Response == null
                ? Results.NotFound()
                : Results.Created($"/api/data/owner-exports/{result.Response.Id}", result.Response);
        }).WithName("CreateOwnerDataExport").WithSummary("Create a complete private export of the current user's data");

        group.MapGet("/owner-exports/{id:guid}", async (
            Guid id,
            IUserDataExportService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var file = await service.GetFileAsync(userId.Value, id, cancellationToken);
            return file == null
                ? Results.NotFound()
                : Results.File(file.Path, "application/zip", file.FileName, enableRangeProcessing: true);
        }).WithName("DownloadOwnerDataExport").WithSummary("Download an owner-authorized data export");
    }
}
