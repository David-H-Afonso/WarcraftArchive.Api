using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace WarcraftArchive.Api.Middleware;

public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;

    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception");
            await HandleExceptionAsync(context, ex);
        }
    }

    private static async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";
        var (statusCode, message) = exception switch
        {
            DbUpdateException { InnerException: SqliteException sqEx } => sqEx.SqliteErrorCode == 19
                ? ((int)HttpStatusCode.Conflict, "Conflict: duplicate or constraint violation")
                : ((int)HttpStatusCode.BadRequest, "Database error"),
            DbUpdateException dbEx =>
                ((int)HttpStatusCode.BadRequest, "Error saving data"),
            ArgumentException argEx =>
                ((int)HttpStatusCode.BadRequest, "Invalid data"),
            UnauthorizedAccessException uaEx =>
                ((int)HttpStatusCode.Forbidden, "Access denied"),
            KeyNotFoundException knfEx =>
                ((int)HttpStatusCode.NotFound, "Resource not found"),
            _ =>
                ((int)HttpStatusCode.InternalServerError, "An unexpected error occurred"),
        };

        context.Response.StatusCode = statusCode;
        var payload = JsonSerializer.Serialize(new { statusCode, message });
        await context.Response.WriteAsync(payload);
    }
}
