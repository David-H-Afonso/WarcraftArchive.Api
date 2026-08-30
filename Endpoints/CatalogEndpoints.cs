using WarcraftArchive.Api.Application.Interfaces;

namespace WarcraftArchive.Api.Endpoints;

public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/catalog").WithTags("Catalog").RequireAuthorization();

        group.MapGet("/search", async (
            string? query,
            string? entityType,
            string? locale,
            int? take,
            ICatalogService service,
            CancellationToken cancellationToken) =>
        Results.Ok(await service.SearchAsync(query, entityType, locale, take ?? 30, cancellationToken)))
            .WithName("SearchCatalog")
            .WithSummary("Search only the local Blizzard catalog database");

        group.MapGet("/{id:guid}", async (
            Guid id,
            ICatalogService service,
            CancellationToken cancellationToken) =>
        {
            var entry = await service.GetAsync(id, cancellationToken);
            return entry == null ? Results.NotFound() : Results.Ok(entry);
        }).WithName("GetCatalogEntry").WithSummary("Get a catalog entry without contacting Blizzard");

        group.MapPost("/{id:guid}/resolve", async (
            Guid id,
            ICatalogService service,
            CancellationToken cancellationToken) =>
        {
            var entry = await service.ResolveDetailAsync(id, cancellationToken);
            return entry == null ? Results.NotFound() : Results.Ok(entry);
        }).WithName("ResolveCatalogDetail").WithSummary("Refresh one public catalog detail and store its local copy");

        group.MapGet("/{id:guid}/image", async (
            Guid id,
            ICatalogService service,
            CancellationToken cancellationToken) =>
        {
            var image = await service.GetImageAsync(id, cancellationToken);
            return image == null
                ? Results.NotFound()
                : Results.File(image.Path, image.ContentType, lastModified: new DateTimeOffset(image.FetchedAt), enableRangeProcessing: true);
        }).AllowAnonymous().WithName("GetCatalogImage").WithSummary("Serve a downloaded public catalog image from local storage");

        group.MapPost("/sync/{entityType}", async (
            string entityType,
            ICatalogService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.SyncAsync(entityType, cancellationToken);
            return result.ErrorCode == "unsupported_entity_type"
                ? Results.BadRequest(result)
                : result.ErrorCode == "provider_unavailable"
                    ? Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable)
                    : Results.Ok(result);
        }).WithName("SyncCatalogIndex").WithSummary("Synchronize one bounded public catalog index");
    }
}
