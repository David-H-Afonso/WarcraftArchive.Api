using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class HubEndpoints
{
    public static void MapHubEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/hubs").WithTags("Character hubs").RequireAuthorization();
        group.MapGet("", async (string? hubType, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId ? Results.Ok(await service.GetAllAsync(userId, hubType, token)) : Results.Unauthorized());
        group.MapPost("", async (CreateHubRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.CreateAsync(userId, request, token) is { } result ? Results.Created($"/api/hubs/{result.Id}", result) : Results.BadRequest(new { error = "invalid_hub" }));
        group.MapPut("/{id:guid}", async (Guid id, UpdateHubRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.UpdateAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/{id:guid}/buildings", async (Guid id, CreateBuildingRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddBuildingAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/{id:guid}/missions", async (Guid id, CreateHubMissionRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddMissionAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/{id:guid}/work-orders", async (Guid id, CreateWorkOrderRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddWorkOrderAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/{id:guid}/champions", async (Guid id, CreateChampionRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddChampionAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/{id:guid}/advancements", async (Guid id, CreateAdvancementRequest request, IHubService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddAdvancementAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
    }
}
