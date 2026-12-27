using System.Security.Claims;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Common;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Application.Services;

namespace WarcraftArchive.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var anon = app.MapGroup("/auth").WithTags("Auth").AllowAnonymous();

        anon.MapPost("/login", async (LoginRequest request, IAuthService authService, LoginThrottle throttle, HttpContext ctx) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password)) return Results.Unauthorized();
            if (!throttle.TryEnter(request.Email))
                return Results.Json(new { message = "Too many attempts. Try again in a few minutes." }, statusCode: StatusCodes.Status429TooManyRequests);
            var userAgent = ctx.Request.Headers.UserAgent.ToString();
            var deviceName = ctx.Request.Headers["X-Device-Name"].ToString();
            var result = await authService.LoginAsync(request.Email, request.Password, userAgent, deviceName);
            return result == null ? Results.Unauthorized() : Results.Ok(result);
        }).RequireRateLimiting("login").WithName("Login").WithSummary("Authenticate with username or email and get access + refresh tokens");

        anon.MapPost("/refresh", async (RefreshRequest request, IAuthService authService, HttpContext ctx) =>
        {
            var userAgent = ctx.Request.Headers.UserAgent.ToString();
            var result = await authService.RefreshAsync(request.RefreshToken, userAgent, request.DeviceName);
            return result == null ? Results.Unauthorized() : Results.Ok(result);
        }).WithName("Refresh").WithSummary("Rotate refresh token and get a new access token");

        anon.MapPost("/logout", async (LogoutRequest request, IAuthService authService) =>
        {
            await authService.LogoutAsync(request.RefreshToken);
            return Results.NoContent();
        }).WithName("Logout").WithSummary("Revoke a refresh token");

        var authed = app.MapGroup("/auth").WithTags("Auth").RequireAuthorization();

        authed.MapGet("/me", (HttpContext ctx) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var email = ctx.User.FindFirst(ClaimTypes.Email)?.Value ?? string.Empty;
            var userName = ctx.User.FindFirst(ClaimTypes.Name)?.Value ?? string.Empty;
            return Results.Ok(new MeResponse(userId.Value, email, userName, ctx.IsAdmin()));
        }).WithName("Me").WithSummary("Get current authenticated user info (reads from token — no DB roundtrip)");

        authed.MapGet("/sessions", async (HttpContext ctx, IAuthService authService) =>
            ctx.GetUserId() is { } userId
                ? Results.Ok(await authService.GetSessionsAsync(userId, ctx.GetSessionId()))
                : Results.Unauthorized()).WithName("GetSessions").WithSummary("List the open sessions of the current user");

        authed.MapDelete("/sessions/{id:guid}", async (Guid id, HttpContext ctx, IAuthService authService) =>
            ctx.GetUserId() is not { } userId ? Results.Unauthorized()
                : await authService.RevokeSessionAsync(userId, id) ? Results.NoContent() : Results.NotFound())
            .WithName("CloseSession").WithSummary("Close one session of the current user");

        authed.MapDelete("/sessions", async (HttpContext ctx, IAuthService authService) =>
        {
            if (ctx.GetUserId() is not { } userId) return Results.Unauthorized();
            await authService.RevokeOtherSessionsAsync(userId, ctx.GetSessionId());
            return Results.NoContent();
        }).WithName("CloseOtherSessions").WithSummary("Close every session of the current user except this one");

        authed.MapPost("/logout-all", async (HttpContext ctx, IAuthService authService) =>
        {
            var userId = ctx.GetUserId();
            if (userId == null) return Results.Unauthorized();
            var count = await authService.LogoutAllAsync(userId.Value);
            return Results.Ok(new { message = $"Revoked {count} active session(s)." });
        }).WithName("LogoutAll").WithSummary("Revoke all refresh tokens for the current user");
    }
}
