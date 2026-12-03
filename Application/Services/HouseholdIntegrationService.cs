using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Integrations;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class HouseholdIntegrationService : IHouseholdIntegrationService
{
    private const string ActiveStatus = "active";
    private const string RevokedStatus = "revoked";
    private const string AuthorizationCodeGrant = "authorization_code";
    private const string RefreshTokenGrant = "refresh_token";

    private readonly AppDbContext _context;
    private readonly HouseholdIntegrationSettings _settings;
    private readonly HashSet<string> _redirectUris;
    private readonly ILogger<HouseholdIntegrationService> _logger;

    public HouseholdIntegrationService(
        AppDbContext context,
        IOptions<HouseholdIntegrationSettings> options,
        ILogger<HouseholdIntegrationService> logger)
    {
        _context = context;
        _settings = options.Value;
        _redirectUris = _settings.RedirectUris
            .Where(IsSafeRegisteredRedirect)
            .ToHashSet(StringComparer.Ordinal);
        _logger = logger;
    }

    public async Task<HouseholdAuthorizationResult> AuthorizeAsync(
        Guid userId,
        HouseholdAuthorizeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_redirectUris.Contains(request.RedirectUri))
            return new(null, "invalid_request");

        if (!string.Equals(request.ClientId, _settings.ClientId, StringComparison.Ordinal)
            || !IsValidState(request.State)
            || !string.Equals(request.CodeChallengeMethod, "S256", StringComparison.Ordinal)
            || !IsValidCodeChallenge(request.CodeChallenge))
        {
            return new(BuildRedirect(request.RedirectUri, request.State, "error", "invalid_request"), null);
        }

        var scopes = NormalizeScopes(request.Scopes);
        if (scopes is null)
            return new(BuildRedirect(request.RedirectUri, request.State, "error", "invalid_scope"), null);

        if (!request.Approved)
            return new(BuildRedirect(request.RedirectUri, request.State, "error", "access_denied"), null);

        var user = await _context.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId && candidate.IsActive, cancellationToken);
        if (user is null)
            return new(null, "invalid_user");

        var now = DateTime.UtcNow;
        var rawCode = GenerateCredential("wic_");
        var connection = new HouseholdConnection
        {
            UserId = user.Id,
            ClientId = _settings.ClientId,
            GrantedScopes = string.Join(' ', scopes),
            Status = ActiveStatus,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var code = new HouseholdAuthorizationCode
        {
            Connection = connection,
            CodeHash = HashCredential(rawCode),
            RedirectUri = request.RedirectUri,
            CodeChallenge = request.CodeChallenge,
            ExpiresAt = now.AddMinutes(PositiveOrDefault(_settings.AuthorizationCodeMinutes, 5)),
        };

        _context.HouseholdConnections.Add(connection);
        _context.HouseholdAuthorizationCodes.Add(code);
        await _context.SaveChangesAsync(cancellationToken);

        return new(BuildRedirect(request.RedirectUri, request.State, "code", rawCode), null);
    }

    public Task<HouseholdTokenResult> TokenAsync(
        HouseholdTokenRequest request,
        CancellationToken cancellationToken = default) =>
        request.GrantType switch
        {
            AuthorizationCodeGrant => ExchangeAuthorizationCodeAsync(request, cancellationToken),
            RefreshTokenGrant => RotateRefreshTokenAsync(request, cancellationToken),
            _ => Task.FromResult(new HouseholdTokenResult(null, "unsupported_grant_type")),
        };

    public async Task RevokeAsync(
        HouseholdRevokeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 512)
            return;

        var tokenHash = HashCredential(request.Token);
        var connectionId = await _context.HouseholdRefreshTokens
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => (Guid?)token.ConnectionId)
            .SingleOrDefaultAsync(cancellationToken);

        connectionId ??= await _context.HouseholdAccessTokens
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => (Guid?)token.ConnectionId)
            .SingleOrDefaultAsync(cancellationToken);

        if (connectionId is null)
            return;

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;
        await _context.HouseholdConnections
            .Where(connection => connection.Id == connectionId.Value)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(connection => connection.Status, RevokedStatus)
                .SetProperty(connection => connection.RevokedAt, now)
                .SetProperty(connection => connection.UpdatedAt, now), cancellationToken);
        await _context.HouseholdAccessTokens
            .Where(token => token.ConnectionId == connectionId.Value && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
        await _context.HouseholdRefreshTokens
            .Where(token => token.ConnectionId == connectionId.Value && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<HouseholdAccessAuthentication?> AuthenticateAccessTokenAsync(
        string rawToken,
        string? requiredScope,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken)
            || rawToken.Length > 512
            || !rawToken.StartsWith("wai_", StringComparison.Ordinal))
            return null;

        var tokenHash = HashCredential(rawToken);
        var now = DateTime.UtcNow;
        var token = await _context.HouseholdAccessTokens
            .Include(candidate => candidate.Connection)
            .ThenInclude(connection => connection.User)
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == tokenHash, cancellationToken);

        if (token is null
            || token.RevokedAt is not null
            || token.ExpiresAt <= now
            || token.Connection.Status != ActiveStatus
            || token.Connection.RevokedAt is not null
            || !token.Connection.User.IsActive)
            return null;

        var scopes = ParseScopes(token.Connection.GrantedScopes);
        if (requiredScope is not null && !scopes.Contains(requiredScope))
            return null;

        token.Connection.LastUsedAt = now;
        token.Connection.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);

        return new(
            token.ConnectionId,
            token.Connection.UserId,
            token.Connection.User.UserName,
            scopes);
    }

    private async Task<HouseholdTokenResult> ExchangeAuthorizationCodeAsync(
        HouseholdTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidTokenClient(request.ClientId)
            || request.RedirectUri is null
            || !_redirectUris.Contains(request.RedirectUri)
            || string.IsNullOrWhiteSpace(request.Code)
            || request.Code.Length > 512
            || !IsValidCodeVerifier(request.CodeVerifier))
            return new(null, "invalid_request");

        var codeHash = HashCredential(request.Code);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var code = await _context.HouseholdAuthorizationCodes
            .Include(candidate => candidate.Connection)
            .ThenInclude(connection => connection.User)
            .SingleOrDefaultAsync(candidate => candidate.CodeHash == codeHash, cancellationToken);
        var now = DateTime.UtcNow;

        if (code is null
            || code.ConsumedAt is not null
            || code.ExpiresAt <= now
            || !string.Equals(code.RedirectUri, request.RedirectUri, StringComparison.Ordinal)
            || !string.Equals(code.Connection.ClientId, request.ClientId, StringComparison.Ordinal)
            || code.Connection.Status != ActiveStatus
            || !code.Connection.User.IsActive
            || !VerifyPkce(code.CodeChallenge, request.CodeVerifier!))
            return new(null, "invalid_grant");

        var consumed = await _context.HouseholdAuthorizationCodes
            .Where(candidate => candidate.Id == code.Id && candidate.ConsumedAt == null && candidate.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.ConsumedAt, now), cancellationToken);
        if (consumed != 1)
            return new(null, "invalid_grant");

        var familyId = Guid.NewGuid();
        var response = IssueTokenPair(code.Connection, familyId, now, persistent: request.PersistentRefreshGrant);
        code.Connection.LastUsedAt = now;
        code.Connection.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(response, null);
    }

    private async Task<HouseholdTokenResult> RotateRefreshTokenAsync(
        HouseholdTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidTokenClient(request.ClientId)
            || string.IsNullOrWhiteSpace(request.RefreshToken)
            || request.RefreshToken.Length > 512)
            return new(null, "invalid_request");

        var tokenHash = HashCredential(request.RefreshToken);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var existing = await _context.HouseholdRefreshTokens
            .Include(token => token.Connection)
            .ThenInclude(connection => connection.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
        var now = DateTime.UtcNow;

        if (existing is null
            || existing.ExpiresAt <= now
            || !string.Equals(existing.Connection.ClientId, request.ClientId, StringComparison.Ordinal)
            || existing.Connection.Status != ActiveStatus
            || !existing.Connection.User.IsActive)
            return new(null, "invalid_grant");

        if (existing.RevokedAt is not null)
        {
            await RevokeFamilyAsync(existing.ConnectionId, existing.FamilyId, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _logger.LogWarning(
                "Household refresh token reuse detected for connection {ConnectionId}; token family revoked.",
                existing.ConnectionId);
            return new(null, "invalid_grant");
        }

        var persistent = request.PersistentRefreshGrant || existing.ExpiresAt == DateTime.MaxValue;
        var replacementId = persistent ? (Guid?)null : Guid.NewGuid();
        if (persistent)
        {
            existing.ExpiresAt = DateTime.MaxValue;
        }
        else
        {
            var claimed = await _context.HouseholdRefreshTokens
                .Where(token => token.Id == existing.Id && token.RevokedAt == null && token.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAt, now)
                    .SetProperty(token => token.ReplacedByTokenId, replacementId), cancellationToken);
            if (claimed != 1)
            {
                await RevokeFamilyAsync(existing.ConnectionId, existing.FamilyId, now, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new(null, "invalid_grant");
            }
        }

        var response = IssueTokenPair(existing.Connection, existing.FamilyId, now, replacementId,
            persistent, persistent ? request.RefreshToken : null);
        existing.Connection.LastUsedAt = now;
        existing.Connection.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(response, null);
    }

    private HouseholdTokenResponse IssueTokenPair(
        HouseholdConnection connection,
        Guid familyId,
        DateTime now,
        Guid? refreshTokenId = null,
        bool persistent = false,
        string? existingRefreshToken = null)
    {
        var accessMinutes = PositiveOrDefault(_settings.AccessTokenMinutes, 15);
        var refreshDays = PositiveOrDefault(_settings.RefreshTokenDays, 30);
        var rawAccessToken = GenerateCredential("wai_");
        var rawRefreshToken = existingRefreshToken ?? GenerateCredential("wir_");
        if (existingRefreshToken is null)
        {
            _context.HouseholdRefreshTokens.Add(new HouseholdRefreshToken
            {
                Id = refreshTokenId ?? Guid.NewGuid(),
                ConnectionId = connection.Id,
                FamilyId = familyId,
                TokenHash = HashCredential(rawRefreshToken),
                CreatedAt = now,
                ExpiresAt = persistent ? DateTime.MaxValue : now.AddDays(refreshDays),
            });
        }
        var accessToken = new HouseholdAccessToken
        {
            ConnectionId = connection.Id,
            FamilyId = familyId,
            TokenHash = HashCredential(rawAccessToken),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(accessMinutes),
        };
        _context.HouseholdAccessTokens.Add(accessToken);

        return new(
            "Bearer",
            rawAccessToken,
            checked(accessMinutes * 60),
            rawRefreshToken,
            checked(refreshDays * 24 * 60 * 60),
            connection.GrantedScopes,
            connection.Id,
            new HouseholdAccountResponse(connection.UserId, connection.User.UserName),
            persistent);
    }

    private async Task RevokeFamilyAsync(
        Guid connectionId,
        Guid familyId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await _context.HouseholdRefreshTokens
            .Where(token => token.ConnectionId == connectionId
                         && token.FamilyId == familyId
                         && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
        await _context.HouseholdAccessTokens
            .Where(token => token.ConnectionId == connectionId
                         && token.FamilyId == familyId
                         && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
    }

    private bool IsValidTokenClient(string clientId) =>
        string.Equals(clientId, _settings.ClientId, StringComparison.Ordinal);

    private static bool IsSafeRegisteredRedirect(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.IsNullOrEmpty(uri.Fragment)
        && !string.IsNullOrEmpty(uri.Host);

    private static bool IsValidState(string state) => !string.IsNullOrEmpty(state) && state.Length <= 512;

    private static bool IsValidCodeChallenge(string challenge) =>
        challenge.Length == 43 && challenge.All(IsBase64UrlCharacter);

    private static bool IsValidCodeVerifier(string? verifier) =>
        verifier is { Length: >= 43 and <= 128 }
        && verifier.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_' or '~');

    private static bool IsBase64UrlCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_';

    private static IReadOnlyList<string>? NormalizeScopes(IReadOnlyList<string>? requestedScopes)
    {
        if (requestedScopes is null || requestedScopes.Count == 0 || requestedScopes.Count > HouseholdScopes.Allowed.Count)
            return null;

        var distinct = requestedScopes.ToHashSet(StringComparer.Ordinal);
        if (distinct.Count != requestedScopes.Count || distinct.Any(scope => !HouseholdScopes.Allowed.Contains(scope)))
            return null;

        return new[]
            {
                HouseholdScopes.ProfileRead,
                HouseholdScopes.DashboardRead,
                HouseholdScopes.TrackingStatusWrite,
            }
            .Where(distinct.Contains)
            .ToArray();
    }

    private static IReadOnlySet<string> ParseScopes(string scopes) =>
        scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

    private static bool VerifyPkce(string expectedChallenge, string verifier)
    {
        var digest = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var actualChallenge = Base64UrlEncode(digest);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actualChallenge),
            Encoding.ASCII.GetBytes(expectedChallenge));
    }

    private static string GenerateCredential(string prefix) =>
        prefix + Base64UrlEncode(RandomNumberGenerator.GetBytes(48));

    private static string HashCredential(string rawCredential) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawCredential))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string BuildRedirect(string redirectUri, string state, string name, string value)
    {
        var separator = redirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{redirectUri}{separator}{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}&state={Uri.EscapeDataString(state)}";
    }

    private static int PositiveOrDefault(int value, int defaultValue) => value > 0 ? value : defaultValue;
}
