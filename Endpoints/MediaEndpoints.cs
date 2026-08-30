using Microsoft.Net.Http.Headers;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;

namespace WarcraftArchive.Api.Endpoints;

public static class MediaEndpoints
{
    public static void MapMediaEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/media").WithTags("Media").RequireAuthorization();

        group.MapPost("/{id:guid}/ingest", async (
            Guid id,
            IMediaService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.IngestAsync(userId.Value, id, cancellationToken);
            if (result.Error == "not_found") return Results.NotFound();
            return result.Response == null
                ? Results.UnprocessableEntity(new { message = "Media could not be downloaded.", errorCode = result.Error })
                : Results.Ok(result.Response);
        }).WithName("IngestMedia").WithSummary("Download an approved external asset into local storage");

        group.MapMethods("/{id:guid}", ["GET", "HEAD"], async (
            Guid id,
            IMediaService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var file = await service.GetFileAsync(userId.Value, id, cancellationToken);
            if (file == null) return Results.NotFound();
            var entityTag = new EntityTagHeaderValue($"\"{file.ContentHash}\"");
            return Results.File(
                file.Path,
                file.ContentType,
                lastModified: new DateTimeOffset(file.FetchedAt),
                entityTag: entityTag,
                enableRangeProcessing: true);
        }).WithName("GetMedia").WithSummary("Serve an owned locally stored media asset");
    }
}
