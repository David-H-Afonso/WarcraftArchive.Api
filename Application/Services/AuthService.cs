using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace WarcraftArchive.Api.Application.Services;

public class AuthService : IAuthService
{
    public const string SessionClaim = "session_id";

    private readonly AppDbContext _context;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<AuthService> _logger;

    public AuthService(AppDbContext context, IOptions<JwtSettings> jwtSettings, ILogger<AuthService> logger)
    {
        _context = context;
        _jwtSettings = jwtSettings.Value;
        _logger = logger;
    }

    // ── Login ─────────────────────────────────────────────────────────────────

    public async Task<LoginResponse?> LoginAsync(string userNameOrEmail, string password, string? userAgent, string? deviceName)
    {
        var name = userNameOrEmail.Trim().ToLower();
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == name && u.IsActive);
        if (user == null)
        {
            // Accounts created before usernames had to be unique may share one: then only the email tells them apart.
            var sameName = await _context.Users.Where(u => u.UserName.ToLower() == name).Take(2).ToListAsync();
            user = sameName is [{ IsActive: true }] ? sameName[0] : null;
        }

        if (user == null || !VerifyPassword(password, user.PasswordHash))
            return null;

        var sessionId = Guid.NewGuid();
        var (accessToken, accessExpires) = GenerateAccessToken(user, sessionId);
        var (rawRefresh, _) = await CreateRefreshTokenAsync(user.Id, sessionId, DateTime.UtcNow, userAgent, deviceName);

        return new LoginResponse(
            UserId: user.Id,
            Email: user.Email,
            UserName: user.UserName,
            IsAdmin: user.IsAdmin,
            AccessToken: accessToken,
            RefreshToken: rawRefresh,
            AccessTokenExpiresAt: accessExpires);
    }

    // ── Refresh ───────────────────────────────────────────────────────────────

    public async Task<RefreshResponse?> RefreshAsync(string rawRefreshToken, string? userAgent, string? deviceName)
    {
        var tokenHash = HashToken(rawRefreshToken);

        var existing = await _context.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash);

        if (existing == null)
            return null;

        // Reuse detection: already-revoked token → possible theft; close that session
        if (!existing.IsActive)
        {
            _logger.LogWarning(
                "Refresh token reuse detected for user {UserId}. Closing that session.",
                existing.UserId);
            var sessionTokens = await _context.RefreshTokens
                .Where(rt => rt.SessionId == existing.SessionId && rt.RevokedAt == null)
                .ToListAsync();
            foreach (var t in sessionTokens)
                t.RevokedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return null;
        }

        if (!existing.User.IsActive)
            return null;

        // Revoke old, issue new (rotation)
        existing.RevokedAt = DateTime.UtcNow;
        var (newRaw, newEntity) = await CreateRefreshTokenAsync(
            existing.UserId, existing.SessionId, existing.SessionStartedAt, userAgent, deviceName);
        existing.ReplacedByTokenId = newEntity.Id;
        await _context.SaveChangesAsync();

        var (accessToken, accessExpires) = GenerateAccessToken(existing.User, existing.SessionId);
        return new RefreshResponse(
            AccessToken: accessToken,
            RefreshToken: newRaw,
            AccessTokenExpiresAt: accessExpires);
    }

    // ── Logout ────────────────────────────────────────────────────────────────

    public async Task<bool> LogoutAsync(string rawRefreshToken)
    {
        var tokenHash = HashToken(rawRefreshToken);
        var token = await _context.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash);
        if (token == null)
            return false;
        token.RevokedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<int> LogoutAllAsync(Guid userId)
    {
        var tokens = await _context.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null)
            .ToListAsync();
        foreach (var t in tokens)
            t.RevokedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return tokens.Count;
    }

    // ── Sessions ──────────────────────────────────────────────────────────────

    public Task<bool> IsSessionActiveAsync(Guid userId, Guid sessionId)
    {
        var now = DateTime.UtcNow;
        return _context.RefreshTokens.AsNoTracking().AnyAsync(rt =>
            rt.SessionId == sessionId && rt.UserId == userId && rt.RevokedAt == null && rt.ExpiresAt > now && rt.User.IsActive);
    }

    public Task<List<UserSessionDto>> GetSessionsAsync(Guid userId, Guid? currentSessionId)
    {
        var now = DateTime.UtcNow;
        return _context.RefreshTokens.AsNoTracking()
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null && rt.ExpiresAt > now)
            .OrderByDescending(rt => rt.CreatedAt)
            .Select(rt => new UserSessionDto(
                rt.SessionId,
                rt.UserAgent,
                DateTime.SpecifyKind(rt.SessionStartedAt, DateTimeKind.Utc),
                DateTime.SpecifyKind(rt.CreatedAt, DateTimeKind.Utc),
                rt.SessionId == currentSessionId))
            .ToListAsync();
    }

    public async Task<bool> RevokeSessionAsync(Guid userId, Guid sessionId)
    {
        var now = DateTime.UtcNow;
        return await _context.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.SessionId == sessionId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(rt => rt.RevokedAt, now)) > 0;
    }

    public Task RevokeOtherSessionsAsync(Guid userId, Guid? currentSessionId)
    {
        var now = DateTime.UtcNow;
        return _context.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.SessionId != currentSessionId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(rt => rt.RevokedAt, now));
    }

    // Usernames and emails share one namespace, so whatever is typed at sign-in means a single account.
    private Task<bool> IsNameTakenAsync(string name, Guid? exceptUserId)
    {
        name = name.ToLower();
        return _context.Users.AnyAsync(u => u.Id != exceptUserId && (u.Email.ToLower() == name || u.UserName.ToLower() == name));
    }

    // ── Create User ───────────────────────────────────────────────────────────

    public async Task<User?> CreateUserAsync(string email, string userName, string password, bool isAdmin)
    {
        email = email.Trim();
        userName = userName.Trim();
        if (await IsNameTakenAsync(email, null) || await IsNameTakenAsync(userName, null))
            return null;

        var user = new User
        {
            Email = email,
            UserName = userName,
            PasswordHash = HashPassword(password),
            IsAdmin = isAdmin,
            IsActive = true,
        };
        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        await SeedDefaultUserDataAsync(user.Id);
        return user;
    }

    private async Task SeedDefaultUserDataAsync(Guid userId)
    {
        if (!await _context.Warbands.AnyAsync(w => w.OwnerUserId == userId && w.Name == "Favourites"))
            _context.Warbands.Add(new Warband { Name = "Favourites", Color = "#7c8cff", OwnerUserId = userId });

        var defaultMotives = new[]
        {
            ("Mounts",      "#e8a44a"),
            ("Transmog",    "#a855f7"),
            ("Achievement", "#3b82f6"),
            ("Anima",       "#6366f1"),
            ("Reputation",  "#10b981"),
            ("Toys",        "#ec4899"),
        };
        foreach (var (name, color) in defaultMotives)
        {
            if (!await _context.UserMotives.AnyAsync(m => m.OwnerUserId == userId && m.Name == name))
                _context.UserMotives.Add(new UserMotive { Name = name, Color = color, OwnerUserId = userId });
        }
        await _context.SaveChangesAsync();
    }

    // ── Update User ───────────────────────────────────────────────────────────

    public async Task<(UserDto? User, string? Error)> UpdateUserAsync(Guid id, UpdateUserRequest req, Guid? currentSessionId = null)
    {
        var user = await _context.Users.FindAsync(id);
        if (user == null) return (null, null);

        var email = req.Email.Trim();
        var userName = req.UserName.Trim();
        if (await IsNameTakenAsync(email, id) || await IsNameTakenAsync(userName, id))
            return (null, "Another user already has that username or email.");

        user.Email = email;
        user.UserName = userName;
        user.IsAdmin = req.IsAdmin;
        user.IsActive = req.IsActive;
        user.UpdatedAt = DateTime.UtcNow;

        var newPassword = !string.IsNullOrEmpty(req.Password);
        if (newPassword)
            user.PasswordHash = HashPassword(req.Password!);

        await _context.SaveChangesAsync();
        if (newPassword)
            await RevokeOtherSessionsAsync(id, currentSessionId);

        return (new UserDto(user.Id, user.Email, user.UserName, user.IsAdmin, user.IsActive,
            user.CreatedAt, user.UpdatedAt), null);
    }

    // ── Delete User ───────────────────────────────────────────────────────────

    public async Task<bool> DeleteUserAsync(Guid id)
    {
        var user = await _context.Users.FindAsync(id);
        if (user == null) return false;

        // Remove all trackings that reference this user's characters or content
        var trackings = await _context.Trackings
            .Where(t => t.Character.OwnerUserId == id || t.Content.OwnerUserId == id)
            .ToListAsync();
        _context.Trackings.RemoveRange(trackings);

        var characters = await _context.Characters.Where(c => c.OwnerUserId == id).ToListAsync();
        _context.Characters.RemoveRange(characters);

        var contents = await _context.Contents.Where(c => c.OwnerUserId == id).ToListAsync();
        _context.Contents.RemoveRange(contents);

        var tokens = await _context.RefreshTokens.Where(t => t.UserId == id).ToListAsync();
        _context.RefreshTokens.RemoveRange(tokens);

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();
        return true;
    }

    // ── Get All Users ─────────────────────────────────────────────────────────

    public async Task<List<UserDto>> GetAllUsersAsync() =>
        await _context.Users
            .OrderBy(u => u.CreatedAt)
            .Select(u => new UserDto(u.Id, u.Email, u.UserName, u.IsAdmin, u.IsActive, u.CreatedAt, u.UpdatedAt))
            .ToListAsync();

    // ── Helpers ───────────────────────────────────────────────────────────────

    public string HashPassword(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12);

    public bool VerifyPassword(string password, string hash) =>
        BCrypt.Net.BCrypt.Verify(password, hash);

    private (string accessToken, DateTime expiresAt) GenerateAccessToken(User user, Guid sessionId)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(_jwtSettings.SecretKey);
        var expires = DateTime.UtcNow.AddMinutes(_jwtSettings.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.UserName),
            new(SessionClaim, sessionId.ToString()),
        };
        if (user.IsAdmin)
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expires,
            Issuer = _jwtSettings.Issuer,
            Audience = _jwtSettings.Audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256Signature),
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return (tokenHandler.WriteToken(token), expires);
    }

    private async Task<(string rawToken, RefreshToken entity)> CreateRefreshTokenAsync(
        Guid userId, Guid sessionId, DateTime sessionStartedAt, string? userAgent, string? deviceName)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var tokenHash = HashToken(rawToken);

        var entity = new RefreshToken
        {
            UserId = userId,
            SessionId = sessionId,
            SessionStartedAt = sessionStartedAt,
            TokenHash = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenDays),
            UserAgent = userAgent,
            DeviceName = deviceName,
        };
        _context.RefreshTokens.Add(entity);
        await _context.SaveChangesAsync();
        return (rawToken, entity);
    }

    public static string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
