using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Application.Interfaces;

namespace WarcraftArchive.Api.Endpoints;

public static class CharacterEndpoints
{
    public static void MapCharacterEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/characters").WithTags("Characters").RequireAuthorization();

        group.MapGet("/", async (ICharacterService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetAllAsync(userId.Value));
        }).WithName("GetCharacters").WithSummary("List characters for the current user");

        group.MapPost("/merge", async (MergeCharactersRequest request, ICharacterService service, HttpContext ctx, CancellationToken cancellationToken) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.MergeAsync(userId.Value, request, cancellationToken);
            return result == null
                ? Results.Conflict(new { error = "characters_cannot_be_merged", message = "Resolve conflicting progress before merging these characters." })
                : Results.Ok(result);
        }).WithName("MergeCharacters").WithSummary("Merge one owner-scoped character into another without losing progress");

        group.MapGet("/{id:guid}", async (Guid id, ICharacterService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var character = await service.GetByIdAsync(id, userId.Value);
            return character == null ? Results.NotFound() : Results.Ok(character);
        }).WithName("GetCharacterById").WithSummary("Get a character by ID");

        group.MapGet("/{id:guid}/image", async (Guid id, ICharacterService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var image = await service.GetImageAsync(id, userId.Value);
            return image == null ? Results.NotFound() : Results.File(image.Path, image.ContentType, lastModified: new DateTimeOffset(image.FetchedAt), enableRangeProcessing: true);
        }).WithName("GetCharacterImage").WithSummary("Serve a locally stored character portrait");

        group.MapPost("/", async (CreateCharacterRequest request, ICharacterService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Name))
                return Results.BadRequest(new { message = "Name is required." });
            if (string.IsNullOrWhiteSpace(request.Class))
                return Results.BadRequest(new { message = "Class is required." });

            var character = await service.CreateAsync(userId.Value, request);
            if (character == null) return Results.NotFound();
            return Results.Created($"/characters/{character.Id}", character);
        }).WithName("CreateCharacter").WithSummary("Create a new character");

        group.MapPut("/{id:guid}", async (Guid id, UpdateCharacterRequest request, ICharacterService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Name))
                return Results.BadRequest(new { message = "Name is required." });
            if (string.IsNullOrWhiteSpace(request.Class))
                return Results.BadRequest(new { message = "Class is required." });

            var character = await service.UpdateAsync(id, userId.Value, request);
            return character == null ? Results.NotFound() : Results.Ok(character);
        }).WithName("UpdateCharacter").WithSummary("Update a character");

        group.MapDelete("/{id:guid}", async (Guid id, ICharacterService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var deleted = await service.DeleteAsync(id, userId.Value);
            return deleted ? Results.NoContent() : Results.NotFound();
        }).WithName("DeleteCharacter").WithSummary("Delete a character");
    }
}
