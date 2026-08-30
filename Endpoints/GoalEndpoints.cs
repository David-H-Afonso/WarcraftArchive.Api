using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class GoalEndpoints
{
    public static void MapGoalEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/goals").WithTags("Goals").RequireAuthorization();
        group.MapGet("", async (bool? includeArchived, IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            return userId == null ? Results.Unauthorized() : Results.Ok(await service.GetAllAsync(userId.Value, includeArchived == true, cancellationToken));
        });
        group.MapGet("/{id:guid}", async (Guid id, IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.GetAsync(userId.Value, id, cancellationToken);
            return result == null ? Results.NotFound() : Results.Ok(result);
        });
        group.MapPost("", async (CreateGoalRequest request, IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.CreateAsync(userId.Value, request, cancellationToken);
            return result == null ? Results.BadRequest(new { error = "invalid_goal" }) : Results.Created($"/api/goals/{result.Id}", result);
        });
        group.MapDelete("/{id:guid}", async (Guid id, IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return await service.ArchiveAsync(userId.Value, id, cancellationToken) ? Results.NoContent() : Results.NotFound();
        });
        group.MapGet("/today", async (IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            return userId == null ? Results.Unauthorized() : Results.Ok(await service.GetTodayAsync(userId.Value, cancellationToken));
        });
        group.MapPost("/activities/{id:guid}/actions", async (Guid id, GoalActionRequest request, IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.ApplyActionAsync(userId.Value, id, request, cancellationToken);
            return result == null ? Results.NotFound() : Results.Ok(result);
        });
        group.MapPost("/completions/{id:guid}/undo", async (Guid id, IGoalService service, HttpContext context, CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return await service.UndoActionAsync(userId.Value, id, cancellationToken) ? Results.NoContent() : Results.NotFound();
        });
    }
}
