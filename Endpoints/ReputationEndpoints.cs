using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class ReputationEndpoints
{
    public static void MapReputationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/reputations").WithTags("Reputations").RequireAuthorization();
        group.MapGet("", async (IReputationService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } id ? Results.Ok(await service.GetAllAsync(id, token)) : Results.Unauthorized());
        group.MapPost("/factions", async (CreateFactionRequest request, IReputationService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } id && await service.CreateFactionAsync(id, request, token) is { } result ? Results.Ok(result) : Results.BadRequest());
        group.MapPost("/tracks", async (CreateReputationTrackRequest request, IReputationService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } id && await service.CreateTrackAsync(id, request, token) is { } result ? Results.Created($"/api/reputations/{result.Id}", result) : Results.BadRequest());
        group.MapPut("/tracks/{id:guid}/progress", async (Guid id, ReputationProgressRequest request, IReputationService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.UpdateProgressAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/tracks/{id:guid}/sources", async (Guid id, CreateReputationSourceRequest request, IReputationService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddSourceAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/tracks/{id:guid}/rewards", async (Guid id, CreateReputationRewardRequest request, IReputationService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddRewardAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
    }
}
