using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(string userNameOrEmail, string password, string? userAgent, string? deviceName);
    Task<RefreshResponse?> RefreshAsync(string rawRefreshToken, string? userAgent, string? deviceName);
    Task<bool> LogoutAsync(string rawRefreshToken);
    Task<int> LogoutAllAsync(Guid userId);
    Task<bool> IsSessionActiveAsync(Guid userId, Guid sessionId);
    Task<List<UserSessionDto>> GetSessionsAsync(Guid userId, Guid? currentSessionId);
    Task<bool> RevokeSessionAsync(Guid userId, Guid sessionId);
    Task RevokeOtherSessionsAsync(Guid userId, Guid? currentSessionId);
    Task<User?> CreateUserAsync(string email, string userName, string password, bool isAdmin);
    /// <summary>Returns the error when the username or the email belong to somebody else.</summary>
    Task<(UserDto? User, string? Error)> UpdateUserAsync(Guid id, UpdateUserRequest req, Guid? currentSessionId = null);
    Task<bool> DeleteUserAsync(Guid id);
    Task<List<UserDto>> GetAllUsersAsync();
    string HashPassword(string password);
    bool VerifyPassword(string password, string hash);
}
