using System.Security.Claims;
using WarcraftArchive.Api.Application.Services;

namespace WarcraftArchive.Api.Common;

public static class HttpContextHelper
{
    public static Guid? GetUserId(this HttpContext context)
    {
        var claim = context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    public static Guid? GetSessionId(this HttpContext context) =>
        Guid.TryParse(context.User?.FindFirst(AuthService.SessionClaim)?.Value, out var id) ? id : null;

    public static bool IsAdmin(this HttpContext context) =>
        context.User?.IsInRole("Admin") ?? false;
}
