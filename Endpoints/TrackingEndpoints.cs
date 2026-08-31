using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Domain.Enums;
using WarcraftArchive.Api.Application.Interfaces;

namespace WarcraftArchive.Api.Endpoints;

public static class TrackingEndpoints
{
    public static void MapTrackingEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/trackings").WithTags("Trackings").RequireAuthorization();

        group.MapGet("/", async (
            ITrackingService service,
            HttpContext ctx,
            Guid? characterId,
            TrackingStatus? status,
            Frequency? frequency,
            string? expansion,
            Guid? motiveId,
            Guid? contentId) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetAllAsync(userId.Value, characterId, status, frequency, expansion, motiveId, contentId));
        }).WithName("GetTrackings")
         .WithSummary("List trackings with optional filters: characterId, status, frequency, expansion, motiveId, contentId");

        group.MapGet("/{id:guid}", async (Guid id, ITrackingService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var tracking = await service.GetByIdAsync(id, userId.Value);
            return tracking == null ? Results.NotFound() : Results.Ok(tracking);
         }).WithName("GetTrackingById").WithSummary("Get a tracking entry by ID");

        group.MapGet("/today", async (ITrackingService service, HttpContext ctx, CancellationToken cancellationToken) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetTodayAsync(userId.Value, cancellationToken));
        }).WithName("GetTodayTrackings").WithSummary("List open tracking entries for today");

        group.MapPost("/{id:guid}/actions", async (
            Guid id,
            TrackingActionRequest request,
            ITrackingService service,
            HttpContext ctx,
            CancellationToken cancellationToken) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var (response, error) = await service.ApplyActionAsync(id, userId.Value, request, cancellationToken);
            if (response == null && error == null) return Results.NotFound();
            if (error != null) return Results.BadRequest(new { message = error });
            return Results.Ok(response);
        }).WithName("ApplyTrackingAction").WithSummary("Apply a Today action to a tracking entry");

        group.MapPost("/", async (CreateTrackingRequest request, ITrackingService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var (dto, error) = await service.CreateAsync(userId.Value, request);
            if (error is "Character not found." or "Content not found.") return Results.NotFound();
            if (error != null) return Results.BadRequest(new { message = error });
            return Results.Created($"/trackings/{dto!.Id}", dto);
        }).WithName("CreateTracking").WithSummary("Create a new tracking entry for a character+content+difficulty");

        group.MapPut("/{id:guid}", async (Guid id, UpdateTrackingRequest request, ITrackingService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var (dto, error) = await service.UpdateAsync(id, userId.Value, request);
            if (dto == null && error == null) return Results.NotFound();
            if (error != null) return Results.BadRequest(new { message = error });
            return Results.Ok(dto);
        }).WithName("UpdateTracking").WithSummary("Update a tracking entry");

        group.MapDelete("/{id:guid}", async (Guid id, ITrackingService service, HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var deleted = await service.DeleteAsync(id, userId.Value);
            return deleted ? Results.NoContent() : Results.NotFound();
        }).WithName("DeleteTracking").WithSummary("Delete a tracking entry");
    }
}
