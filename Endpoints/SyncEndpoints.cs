using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Endpoints;

public static class SyncEndpoints
{
    public static void MapSyncEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/sync").WithTags("Synchronization").RequireAuthorization();

        group.MapPost("/runs", async (
            StartSyncRequest request,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Provider) || string.IsNullOrWhiteSpace(request.SyncType))
                return Results.BadRequest(new { message = "Provider and syncType are required." });

            var result = await service.QueueAsync(userId.Value, request, cancellationToken: cancellationToken);
            if (result.Error is "unsupported_sync" or "invalid_scope")
                return Results.BadRequest(new { message = "Unsupported synchronization provider, type, or scope." });
            if (result.Error == "sync_already_running")
                return Results.Conflict(new { message = "A matching synchronization is already queued or running.", result.ActiveRunId });
            return Results.Accepted($"/api/sync/runs/{result.Run!.Id}", result.Run);
        }).WithName("QueueSyncRun").WithSummary("Queue one owner-scoped synchronization batch");

        group.MapPost("/runs/{id:guid}/cancel", async (
            Guid id,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await service.CancelAsync(userId.Value, id, cancellationToken);
            return result.Error == "not_found" ? Results.NotFound() : Results.Ok(result.Run);
        }).WithName("CancelSyncRun").WithSummary("Request cancellation of a queued or running sync");

        group.MapGet("/status", async (
            string? provider,
            string? syncType,
            string? targetKey,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetStatusAsync(
                userId.Value,
                provider ?? "fixture",
                syncType ?? "metadata",
                targetKey,
                cancellationToken));
        }).WithName("GetSyncStatus").WithSummary("Get local synchronization freshness and status");

        group.MapGet("/runs", async (
            string? provider,
            string? syncType,
            string? targetKey,
            int? take,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetRunsAsync(
                userId.Value,
                provider,
                syncType,
                take ?? 20,
                targetKey,
                cancellationToken));
        }).WithName("GetSyncRuns").WithSummary("List owner-scoped synchronization history");

        group.MapGet("/runs/{id:guid}", async (
            Guid id,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var run = await service.GetRunAsync(userId.Value, id, cancellationToken);
            return run == null ? Results.NotFound() : Results.Ok(run);
        }).WithName("GetSyncRun").WithSummary("Get an owner-scoped synchronization run");

        group.MapGet("/records/{id:guid}/revisions", async (
            Guid id,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetRevisionSummariesAsync(userId.Value, id, cancellationToken));
        }).WithName("GetSyncRecordRevisions").WithSummary("List revisions for an owned external record");

        group.MapGet("/records/{id:guid}/revisions/{number:int}", async (
            Guid id,
            int number,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var revision = await service.GetRevisionAsync(userId.Value, id, number, cancellationToken);
            return revision == null ? Results.NotFound() : Results.Ok(revision);
        }).WithName("GetSyncRecordRevision").WithSummary("Get one owned external record revision");

        group.MapGet("/schedules", async (
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return Results.Ok(await service.GetSchedulesAsync(userId.Value, cancellationToken));
        }).WithName("GetSyncSchedules").WithSummary("List configured synchronization schedules");

        group.MapPost("/schedules", async (
            SyncScheduleRequest request,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var schedule = await service.UpsertScheduleAsync(userId.Value, null, request, cancellationToken);
            return schedule == null
                ? Results.BadRequest(new { message = "Invalid provider, scope, or schedule interval." })
                : Results.Ok(schedule);
        }).WithName("CreateSyncSchedule").WithSummary("Create or update an owner-scoped schedule");

        group.MapPut("/schedules/{id:guid}", async (
            Guid id,
            SyncScheduleRequest request,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var schedule = await service.UpsertScheduleAsync(userId.Value, id, request, cancellationToken);
            return schedule == null ? Results.NotFound() : Results.Ok(schedule);
        }).WithName("UpdateSyncSchedule").WithSummary("Update an owner-scoped schedule");

        group.MapDelete("/schedules/{id:guid}", async (
            Guid id,
            ISyncService service,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            return await service.DeleteScheduleAsync(userId.Value, id, cancellationToken)
                ? Results.NoContent()
                : Results.NotFound();
        }).WithName("DeleteSyncSchedule").WithSummary("Delete an owner-scoped schedule");

        group.MapPost("/maintenance/purge-expired", async (
            ExternalPurgeRequest request,
            IUserDataExportService exportService,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var userId = context.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var result = await exportService.PurgeExternalAsync(userId.Value, request, cancellationToken);
            if (result.Error == "sync_active")
                return Results.Conflict(new { message = "Stop the active synchronization before purging external snapshots.", errorCode = result.Error });
            return result.Error == null
                ? Results.Ok(new PurgeExpiredResponse(result.PurgedRecords))
                : Results.BadRequest(new { message = "External purge was not authorized.", errorCode = result.Error });
        }).WithName("PurgeExternalSnapshots").WithSummary("Purge external snapshots only after a valid owner export");
    }
}
