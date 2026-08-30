using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class AppearanceEndpoints
{
    public static void MapAppearanceEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/appearances").WithTags("Appearances").RequireAuthorization();
        group.MapGet("/sets", async (string? expansion, string? className, IAppearanceService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId ? Results.Ok(await service.GetSetsAsync(userId, expansion, className, token)) : Results.Unauthorized());
        group.MapGet("/sets/{id:guid}", async (Guid id, IAppearanceService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.GetSetAsync(userId, id, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/sets", async (CreateAppearanceSetRequest request, IAppearanceService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.CreateSetAsync(userId, request, token) is { } result ? Results.Created($"/api/appearances/sets/{result.Id}", result) : Results.BadRequest());
        group.MapPost("/sets/{id:guid}/pieces", async (Guid id, CreateAppearanceRequest request, IAppearanceService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddAppearanceAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPost("/pieces/{id:guid}/sources", async (Guid id, CreateAppearanceSourceRequest request, IAppearanceService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.AddSourceAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
        group.MapPut("/pieces/{id:guid}/ownership", async (Guid id, AppearanceOwnershipRequest request, IAppearanceService service, HttpContext context, CancellationToken token) => context.GetUserId() is { } userId && await service.SetOwnershipAsync(userId, id, request, token) is { } result ? Results.Ok(result) : Results.NotFound());
    }
}
