using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class MountEndpoints
{
    public static void MapMountEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/mounts").WithTags("Mounts").RequireAuthorization();
        group.MapGet("", async (bool? missingOnly, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is { } userId ? Results.Ok(await service.GetAllAsync(userId, missingOnly == true, cancellationToken)) : Results.Unauthorized());
        group.MapGet("/{id:guid}", async (Guid id, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await GetAsync(service, userId, id, cancellationToken));
        group.MapPost("", async (CreateMountRequest request, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await CreateAsync(service, userId, request, cancellationToken));
        group.MapPost("/follow", async (FollowCatalogMountRequest request, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await FollowAsync(service, userId, request, cancellationToken));
        group.MapPost("/{id:guid}/refresh", async (Guid id, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await RefreshAsync(service, userId, id, context, cancellationToken));
        group.MapPost("/{id:guid}/sources", async (Guid id, CreateMountSourceRequest request, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await SourceAsync(service, userId, id, request, cancellationToken));
        group.MapPut("/{id:guid}/ownership", async (Guid id, MountOwnershipRequest request, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await OwnershipAsync(service, userId, id, request, cancellationToken));
        group.MapPost("/sources/{id:guid}/attempts", async (Guid id, MountAttemptRequest request, IMountService service, HttpContext context, CancellationToken cancellationToken) => context.GetUserId() is not { } userId ? Results.Unauthorized() : await AttemptAsync(service, userId, id, request, cancellationToken));
    }

    private static async Task<IResult> GetAsync(IMountService service, Guid userId, Guid id, CancellationToken token) => (await service.GetAsync(userId, id, token)) is { } result ? Results.Ok(result) : Results.NotFound();
    private static async Task<IResult> CreateAsync(IMountService service, Guid userId, CreateMountRequest request, CancellationToken token) => (await service.CreateAsync(userId, request, token)) is { } result ? Results.Created($"/api/mounts/{result.Id}", result) : Results.BadRequest(new { error = "invalid_mount" });
    private static async Task<IResult> FollowAsync(IMountService service, Guid userId, FollowCatalogMountRequest request, CancellationToken token) => (await service.FollowCatalogMountAsync(userId, request, token)) is { } result ? Results.Ok(result) : Results.NotFound();
    private static async Task<IResult> RefreshAsync(IMountService service, Guid userId, Guid id, HttpContext context, CancellationToken token)
    {
        try
        {
            var result = await service.RefreshFromCatalogAsync(userId, id, token);
            return result is { } value
                ? Results.Ok(value)
                : Results.NotFound(new { error = "mount_not_found_or_not_followed" });
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException exception)
        {
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("MountRefresh");
            logger.LogError(exception, "Mount refresh could not be saved for mount {MountId}", id);
            var reason = exception.InnerException is Microsoft.Data.Sqlite.SqliteException sqlite
                ? sqlite.SqliteErrorCode switch
                {
                    5 or 6 => "database_busy",
                    19 => "constraint_violation",
                    _ => "database_error",
                }
                : "database_error";
            return Results.UnprocessableEntity(new { error = "mount_refresh_could_not_be_saved", reason });
        }
        catch (ArgumentException)
        {
            return Results.BadRequest(new { error = "mount_refresh_invalid_local_data" });
        }
    }
    private static async Task<IResult> SourceAsync(IMountService service, Guid userId, Guid id, CreateMountSourceRequest request, CancellationToken token) => (await service.AddSourceAsync(userId, id, request, token)) is { } result ? Results.Ok(result) : Results.NotFound();
    private static async Task<IResult> OwnershipAsync(IMountService service, Guid userId, Guid id, MountOwnershipRequest request, CancellationToken token) => (await service.SetOwnershipAsync(userId, id, request, token)) is { } result ? Results.Ok(result) : Results.NotFound();
    private static async Task<IResult> AttemptAsync(IMountService service, Guid userId, Guid id, MountAttemptRequest request, CancellationToken token) => (await service.AddAttemptAsync(userId, id, request, token)) is { } result ? Results.Ok(result) : Results.NotFound();
}
