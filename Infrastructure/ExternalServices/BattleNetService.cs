using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Integrations;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Infrastructure.ExternalServices;

public sealed class BattleNetService : IBattleNetService
{
    private const string ActiveStatus = "active";
    private const string NeedsReconnectStatus = "needs_reconnect";
    private const string RevokedStatus = "revoked";
    private const string AuthorizationEndpoint = "https://oauth.battle.net/authorize";
    private const string TokenEndpoint = "https://oauth.battle.net/token";

    private readonly AppDbContext _context;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly BattleNetSettings _settings;
    private readonly IDataProtector _protector;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BattleNetService> _logger;
    private readonly IMountService _mountService;
    private readonly IMediaStorage? _mediaStorage;
    private readonly IBlizzardGameDataClient? _gameDataClient;
    private readonly MediaStorageSettings? _mediaStorageSettings;

    public BattleNetService(
        AppDbContext context,
        IHttpClientFactory httpClientFactory,
        IOptions<BattleNetSettings> settings,
        IDataProtectionProvider protectionProvider,
        TimeProvider timeProvider,
        ILogger<BattleNetService> logger,
        IMountService mountService,
        IMediaStorage? mediaStorage = null,
        IBlizzardGameDataClient? gameDataClient = null,
        IOptions<MediaStorageSettings>? mediaStorageSettings = null)
    {
        _context = context;
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _protector = protectionProvider.CreateProtector("WarcraftArchive.BattleNet.v1");
        _timeProvider = timeProvider;
        _logger = logger;
        _mountService = mountService;
        _mediaStorage = mediaStorage;
        _gameDataClient = gameDataClient;
        _mediaStorageSettings = mediaStorageSettings?.Value;
    }

    public async Task<BattleNetAuthorizationResponse?> CreateAuthorizationAsync(
        Guid userId,
        string? redirectUri = null,
        CancellationToken cancellationToken = default)
    {
        var userExists = await _context.Users.AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.IsActive, cancellationToken);
        if (!userExists) return null;

        var callback = SelectRedirectUri(redirectUri);
        if (callback == null || !HasValidSettings()) return null;

        var state = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var verifier = Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
        var now = UtcNow();
        await _context.BattleNetOAuthStates
            .Where(existing => existing.UserId == userId && existing.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
        _context.BattleNetOAuthStates.Add(new BattleNetOAuthState
        {
            UserId = userId,
            StateHash = Hash(state),
            CodeVerifierProtected = _protector.Protect(verifier),
            RedirectUri = callback,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(Math.Clamp(_settings.StateLifetimeMinutes, 1, 15)),
        });
        await _context.SaveChangesAsync(cancellationToken);

        var challenge = Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = QueryString.Create(
        [
            new KeyValuePair<string, string?>("response_type", "code"),
            new KeyValuePair<string, string?>("client_id", _settings.ClientId),
            new KeyValuePair<string, string?>("redirect_uri", callback),
            new KeyValuePair<string, string?>("scope", "openid wow.profile"),
            new KeyValuePair<string, string?>("state", state),
            new KeyValuePair<string, string?>("code_challenge", challenge),
            new KeyValuePair<string, string?>("code_challenge_method", "S256"),
        ]);
        return new BattleNetAuthorizationResponse(AuthorizationEndpoint + query.ToUriComponent());
    }

    public async Task<BattleNetCallbackResponse> CompleteAuthorizationAsync(
        string code,
        string state,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 2048
            || string.IsNullOrWhiteSpace(state) || state.Length > 512)
            return new(null, "invalid_request");

        var now = UtcNow();
        var stateHash = Hash(state);
        var oauthState = await _context.BattleNetOAuthStates.FirstOrDefaultAsync(candidate =>
            candidate.StateHash == stateHash
            && candidate.ConsumedAt == null
            && candidate.ExpiresAt > now, cancellationToken);
        if (oauthState == null) return new(null, "invalid_state");

        var consumed = await _context.BattleNetOAuthStates
            .Where(candidate => candidate.Id == oauthState.Id
                && candidate.ConsumedAt == null
                && candidate.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.ConsumedAt, now), cancellationToken);
        if (consumed != 1) return new(null, "invalid_state");

        try
        {
            var verifier = _protector.Unprotect(oauthState.CodeVerifierProtected);
            using var token = await ExchangeCodeAsync(code, verifier, oauthState.RedirectUri, cancellationToken);
            var tokenRoot = token.RootElement;
            var accessToken = GetString(tokenRoot, "access_token");
            if (string.IsNullOrWhiteSpace(accessToken)) return new(null, "invalid_token_response");

            var refreshToken = GetString(tokenRoot, "refresh_token");
            var expiresIn = GetInt32(tokenRoot, "expires_in") ?? 0;
            using var userInfo = await GetJsonAsync(
                new Uri("https://oauth.battle.net/userinfo"), accessToken, cancellationToken);
            using var profile = await GetJsonAsync(
                CreateApiUri("/profile/user/wow", "profile"), accessToken, cancellationToken);
            using var mountCollection = await GetJsonAsync(
                CreateApiUri("/profile/user/wow/collections/mounts", "profile"), accessToken, cancellationToken);
            var accountId = GetString(userInfo.RootElement, "sub");
            if (string.IsNullOrWhiteSpace(accountId)) return new(null, "invalid_identity_response");

            var connection = await UpsertConnectionAsync(
                oauthState.UserId,
                accountId,
                GetString(userInfo.RootElement, "battletag"),
                accessToken,
                refreshToken,
                expiresIn,
                profile.RootElement,
                cancellationToken);
            await _mountService.ApplyCollectionAsync(
                oauthState.UserId,
                GetCollectionIds(mountCollection.RootElement, "mounts"),
                cancellationToken);
            return new(ToResponse(connection), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Battle.net authorization failed with provider status {StatusCode}", exception.StatusCode);
            return new(null, exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "provider_unauthorized"
                : "provider_unavailable");
        }
        catch (JsonException)
        {
            return new(null, "invalid_provider_response");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Battle.net authorization could not be completed");
            return new(null, "provider_error");
        }
    }

    public async Task<BattleNetConnectionResponse?> GetConnectionAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var connection = await _context.BattleNetConnections
            .Include(candidate => candidate.ExternalIdentities)
            .Include(candidate => candidate.WowAccounts)
                .ThenInclude(account => account.ExternalIdentities)
            .FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (connection != null)
        {
            if (!string.Equals(connection.Region, _settings.Region, StringComparison.OrdinalIgnoreCase))
            {
                connection.Status = NeedsReconnectStatus;
                connection.LastErrorCode = "region_changed";
                connection.LastErrorAt = UtcNow();
                connection.UpdatedAt = UtcNow();
            }
            await ReconcileManualCharacterLinksAsync(connection, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
        }
        return connection == null ? null : ToResponse(connection);
    }

    public async Task<BattleNetOperationResponse> SyncRosterAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var connection = await _context.BattleNetConnections
            .Include(candidate => candidate.ExternalIdentities)
            .Include(candidate => candidate.WowAccounts)
                .ThenInclude(account => account.ExternalIdentities)
            .FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (connection == null) return new(false, "not_connected");
        if (connection.Status == RevokedStatus || string.IsNullOrWhiteSpace(connection.AccessTokenProtected))
            return new(false, "needs_reconnect", ToResponse(connection));
        try
        {
            var accessToken = _protector.Unprotect(connection.AccessTokenProtected);
            if (connection.AccessTokenExpiresAt <= UtcNow())
            {
                accessToken = await RefreshAccessTokenAsync(connection, cancellationToken)
                    ?? throw new BattleNetReconnectRequiredException();
            }

            JsonDocument profile;
            JsonDocument mountCollection;
            BattleNetRosterSyncSummary realmSummary;
            try
            {
                profile = await GetJsonAsync(
                    CreateApiUri("/profile/user/wow", "profile"), accessToken, cancellationToken);
                mountCollection = await GetJsonAsync(
                    CreateApiUri("/profile/user/wow/collections/mounts", "profile"), accessToken, cancellationToken);
            }
            catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                accessToken = await RefreshAccessTokenAsync(connection, cancellationToken)
                    ?? throw new BattleNetReconnectRequiredException();
                profile = await GetJsonAsync(
                    CreateApiUri("/profile/user/wow", "profile"), accessToken, cancellationToken);
                mountCollection = await GetJsonAsync(
                    CreateApiUri("/profile/user/wow/collections/mounts", "profile"), accessToken, cancellationToken);
            }
            using (profile)
            using (mountCollection)
            {
            await UpsertRosterAsync(connection, profile.RootElement, accessToken, cancellationToken);
            await ReconcileManualCharacterLinksAsync(connection, cancellationToken);
            await RemoveStaleExternalCharactersAsync(connection, cancellationToken);
            realmSummary = await ReconcileSelectedRealmsAsync(connection, cancellationToken);
            await _mountService.ApplyCollectionAsync(
                userId,
                 GetCollectionIds(mountCollection.RootElement, "mounts"),
                 cancellationToken);
            }
            connection.Status = ActiveStatus;
            connection.LastSyncedAt = UtcNow();
            connection.LastErrorAt = null;
            connection.LastErrorCode = null;
            connection.UpdatedAt = UtcNow();
            await _context.SaveChangesAsync(cancellationToken);
            return new(true, null, ToResponse(connection), realmSummary);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (BattleNetReconnectRequiredException)
        {
            connection.Status = NeedsReconnectStatus;
            connection.LastErrorCode = "token_expired";
            connection.LastErrorAt = UtcNow();
            connection.UpdatedAt = UtcNow();
            await _context.SaveChangesAsync(cancellationToken);
            return new(false, "needs_reconnect", ToResponse(connection));
        }
        catch (HttpRequestException exception)
        {
            connection.Status = exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? NeedsReconnectStatus : ActiveStatus;
            connection.LastErrorCode = exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "token_rejected" : "provider_unavailable";
            connection.LastErrorAt = UtcNow();
            connection.UpdatedAt = UtcNow();
            await _context.SaveChangesAsync(cancellationToken);
            return new(false, connection.LastErrorCode, ToResponse(connection));
        }
        catch (JsonException)
        {
            connection.LastErrorCode = "invalid_provider_response";
            connection.LastErrorAt = UtcNow();
            connection.UpdatedAt = UtcNow();
            await _context.SaveChangesAsync(cancellationToken);
            return new(false, connection.LastErrorCode, ToResponse(connection));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Battle.net roster synchronization failed");
            connection.LastErrorCode = "provider_error";
            connection.LastErrorAt = UtcNow();
            connection.UpdatedAt = UtcNow();
            await _context.SaveChangesAsync(cancellationToken);
            return new(false, connection.LastErrorCode, ToResponse(connection));
        }
    }

    public async Task<BattleNetConnectionResponse?> SetSelectedRealmsAsync(
        Guid userId,
        IReadOnlyList<string>? realms,
        CancellationToken cancellationToken = default)
    {
        var connection = await _context.BattleNetConnections
            .Include(candidate => candidate.ExternalIdentities)
            .Include(candidate => candidate.WowAccounts)
                .ThenInclude(account => account.ExternalIdentities)
            .FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (connection == null) return null;

        var normalized = realms?
            .Where(realm => !string.IsNullOrWhiteSpace(realm))
            .Select(NormalizeRealm)
            .Where(realm => realm.Length <= 200)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(realm => realm, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        connection.SelectedRealmsJson = normalized == null ? null : JsonSerializer.Serialize(normalized);
        connection.UpdatedAt = UtcNow();
        await _context.SaveChangesAsync(cancellationToken);
        return ToResponse(connection);
    }

    public async Task<bool> DisconnectAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var connection = await _context.BattleNetConnections
            .Include(candidate => candidate.ExternalIdentities)
            .Include(candidate => candidate.WowAccounts)
                .ThenInclude(account => account.ExternalIdentities)
            .FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (connection == null) return false;

        var localCharacterIds = connection.ExternalIdentities
            .Where(identity => identity.CharacterId.HasValue)
            .Select(identity => identity.CharacterId!.Value)
            .ToList();
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var characterId in localCharacterIds)
        {
            var character = await _context.Characters.FirstOrDefaultAsync(
                candidate => candidate.Id == characterId && candidate.OwnerUserId == userId, cancellationToken);
            if (character != null)
            {
                // Detach the provider identity but retain the local character row and its progress.
                character.IsExternal = false;
            }
        }
        _context.BattleNetConnections.Remove(connection);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<JsonDocument> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint);
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_settings.ClientId}:{_settings.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = codeVerifier,
        });
        using var response = await _httpClientFactory.CreateClient("battlenet").SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Battle.net token exchange failed.", null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task<JsonDocument> GetJsonAsync(Uri uri, string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClientFactory.CreateClient("battlenet").SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Battle.net profile request failed.", null, response.StatusCode);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task<string?> RefreshAccessTokenAsync(
        BattleNetConnection connection,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connection.RefreshTokenProtected)) return null;

        string refreshToken;
        try
        {
            refreshToken = _protector.Unprotect(connection.RefreshTokenProtected);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint);
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_settings.ClientId}:{_settings.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        });

        using var response = await _httpClientFactory.CreateClient("battlenet").SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var accessToken = GetString(document.RootElement, "access_token");
        if (string.IsNullOrWhiteSpace(accessToken)) return null;

        var rotatedRefreshToken = GetString(document.RootElement, "refresh_token");
        var expiresIn = GetInt32(document.RootElement, "expires_in") ?? 3600;
        connection.AccessTokenProtected = _protector.Protect(accessToken);
        if (!string.IsNullOrWhiteSpace(rotatedRefreshToken))
            connection.RefreshTokenProtected = _protector.Protect(rotatedRefreshToken);
        connection.AccessTokenExpiresAt = UtcNow().AddSeconds(Math.Clamp(expiresIn, 60, 86400));
        connection.Status = ActiveStatus;
        connection.LastErrorAt = null;
        connection.LastErrorCode = null;
        connection.UpdatedAt = UtcNow();
        return accessToken;
    }

    private async Task<BattleNetConnection> UpsertConnectionAsync(
        Guid userId,
        string accountId,
        string? battleTag,
        string accessToken,
        string? refreshToken,
        int expiresIn,
        JsonElement profile,
        CancellationToken cancellationToken)
    {
        var now = UtcNow();
        var connection = await _context.BattleNetConnections
            .Include(candidate => candidate.ExternalIdentities)
            .Include(candidate => candidate.WowAccounts)
                .ThenInclude(account => account.ExternalIdentities)
            .FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        var accountUsedByAnotherUser = await _context.BattleNetConnections.AnyAsync(candidate =>
            candidate.UserId != userId
            && candidate.BattleNetAccountId == accountId
            && candidate.Region == _settings.Region
            && candidate.Status != RevokedStatus, cancellationToken);
        if (accountUsedByAnotherUser)
            throw new InvalidOperationException("Battle.net account is already linked.");

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        if (connection == null)
        {
            connection = new BattleNetConnection
            {
                UserId = userId,
                BattleNetAccountId = accountId,
                Region = _settings.Region,
                Locale = _settings.Locale,
                GrantedScopes = "openid wow.profile",
                CreatedAt = now,
            };
            _context.BattleNetConnections.Add(connection);
        }
        connection.BattleNetAccountId = accountId;
        connection.BattleTag = NormalizePresentationValue(battleTag, 200);
        connection.Region = _settings.Region;
        connection.Locale = _settings.Locale;
        connection.AccessTokenProtected = _protector.Protect(accessToken);
        connection.RefreshTokenProtected = string.IsNullOrWhiteSpace(refreshToken) ? null : _protector.Protect(refreshToken);
        connection.AccessTokenExpiresAt = now.AddSeconds(Math.Clamp(expiresIn, 60, 86400));
        connection.Status = ActiveStatus;
        connection.LastSyncedAt = now;
        connection.LastErrorAt = null;
        connection.LastErrorCode = null;
        connection.UpdatedAt = now;
        await UpsertRosterAsync(connection, profile, accessToken, cancellationToken);
        await ReconcileManualCharacterLinksAsync(connection, cancellationToken);
        await RemoveStaleExternalCharactersAsync(connection, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return connection;
    }

    private async Task UpsertRosterAsync(
        BattleNetConnection connection,
        JsonElement profile,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        if (!profile.TryGetProperty("wow_accounts", out var accounts)
            || accounts.ValueKind != JsonValueKind.Array)
            throw new JsonException("Missing wow account list.");

        var now = UtcNow();
        var expiresAt = now.AddDays(30);
        var selectedRealms = ReadSelectedRealms(connection.SelectedRealmsJson);
        var seenAccounts = new HashSet<string>(StringComparer.Ordinal);
        var seenIdentities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var accountElement in accounts.EnumerateArray())
        {
            var accountId = GetScalar(accountElement, "id");
            if (string.IsNullOrWhiteSpace(accountId)) throw new JsonException("Missing WoW account id.");
            seenAccounts.Add(accountId);
            var account = connection.WowAccounts.FirstOrDefault(candidate => candidate.ExternalId == accountId);
            if (account == null)
            {
                account = new WowAccount
                {
                    Connection = connection,
                    ExternalId = accountId,
                    Region = _settings.Region,
                    CreatedAt = now,
                };
                _context.WowAccounts.Add(account);
            }
            account.Status = ActiveStatus;
            account.LastSeenAt = now;
            account.ExpiresAt = expiresAt;
            account.UpdatedAt = now;
            if (!accountElement.TryGetProperty("characters", out var characters)
                || characters.ValueKind != JsonValueKind.Array) continue;

            foreach (var characterElement in characters.EnumerateArray())
            {
                if (!TryGetCharacterIdentity(characterElement, accountId, out var externalId, out var canonicalUrl))
                    continue;
                seenIdentities.Add(externalId);
                var identity = connection.ExternalIdentities.FirstOrDefault(candidate =>
                    candidate.EntityType == "character" && candidate.ExternalId == externalId);
                if (identity == null)
                {
                    identity = new ExternalIdentity
                    {
                        Connection = connection,
                        WowAccount = account,
                        EntityType = "character",
                        ExternalId = externalId,
                        CreatedAt = now,
                    };
                    _context.ExternalIdentities.Add(identity);
                }
                identity.WowAccount = account;
                identity.CanonicalUrl = canonicalUrl;
                identity.DisplayName = GetNestedString(characterElement, "name");
                identity.RealmSlug = GetNestedString(characterElement, "realm", "slug");
                identity.Faction = GetNestedString(characterElement, "faction", "name");
                identity.ClassName = GetNestedString(characterElement, "playable_class", "name");
                identity.RaceName = GetNestedString(characterElement, "playable_race", "name");
                identity.Level = GetInt32(characterElement, "level");
                if (identity.Status == "merged" && identity.CharacterId == null)
                    continue;
                identity.Status = ActiveStatus;
                identity.LastSeenAt = now;
                identity.ExpiresAt = expiresAt;
                identity.UpdatedAt = now;

                if (selectedRealms != null && !selectedRealms.Contains(NormalizeRealm(identity.RealmSlug)))
                {
                    identity.Status = "filtered";
                    continue;
                }

                Character? character = identity.CharacterId.HasValue
                    ? await _context.Characters.FirstOrDefaultAsync(candidate => candidate.Id == identity.CharacterId.Value, cancellationToken)
                    : null;
                if (character == null)
                {
                    character = new Character
                    {
                        OwnerUserId = connection.UserId,
                        IsExternal = true,
                        Name = identity.DisplayName ?? externalId,
                        Class = identity.ClassName ?? "Unknown",
                        Race = identity.RaceName,
                        Level = identity.Level,
                    };
                    _context.Characters.Add(character);
                    identity.Character = character;
                }
                else if (character.OwnerUserId == connection.UserId)
                {
                    character.IsExternal = true;
                    character.Name = identity.DisplayName ?? character.Name;
                    character.Class = identity.ClassName ?? character.Class;
                    character.Race = identity.RaceName ?? character.Race;
                    character.Level = identity.Level ?? character.Level;
                }

                if (character != null && !HasStoredCharacterImage(character) && !string.IsNullOrWhiteSpace(accessToken))
                    await TryRefreshCharacterMediaAsync(character, characterElement, accessToken, cancellationToken);
            }
        }

        foreach (var account in connection.WowAccounts.Where(account => !seenAccounts.Contains(account.ExternalId)))
        {
            account.Status = "unavailable";
            account.UpdatedAt = now;
        }
        foreach (var identity in connection.ExternalIdentities.Where(identity => !seenIdentities.Contains(identity.ExternalId)))
        {
            identity.Status = "unavailable";
            identity.UpdatedAt = now;
        }
    }

    private async Task TryRefreshCharacterMediaAsync(
        Character character,
        JsonElement characterElement,
        string accessToken,
        CancellationToken cancellationToken)
    {
        try
        {
            if (_mediaStorage == null) return;
            string? imageUrl;
            try
            {
                imageUrl = await GetCharacterMediaUrlAsync(characterElement, accessToken, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                _logger.LogDebug(exception, "Character portrait was unavailable for {CharacterId}; trying race fallback", character.Id);
                imageUrl = null;
            }
            var imageSource = "character-media";
            if (imageUrl == null && _gameDataClient != null)
            {
                var raceHref = GetNestedString(characterElement, "playable_race", "key", "href")
                    ?? await TryGetCharacterRaceHrefAsync(characterElement, accessToken, cancellationToken);
                var raceId = raceHref == null ? null : GetLastPathSegment(raceHref);
                if (raceId != null)
                {
                    imageUrl = await _gameDataClient.GetMediaUrlAsync("playable-race", raceId, _settings.Locale, cancellationToken);
                    imageSource = "race-fallback";
                }
            }

            var stored = await DownloadAndStoreImageAsync(imageUrl, cancellationToken);
            if (stored == null) return;
            character.ImageStorageKey = stored.StorageKey;
            character.ImageContentType = stored.ContentType;
            character.ImageHash = stored.ContentHash;
            character.ImageFetchedAt = UtcNow();
            character.ImageSource = imageSource;
        }
        catch (HttpRequestException exception)
        {
            _logger.LogDebug(exception, "Character media was unavailable for {CharacterId}", character.Id);
        }
        catch (JsonException exception)
        {
            _logger.LogDebug(exception, "Character media response was invalid for {CharacterId}", character.Id);
        }
    }

    private bool HasStoredCharacterImage(Character character)
    {
        if (string.IsNullOrWhiteSpace(character.ImageStorageKey)
            || string.IsNullOrWhiteSpace(character.ImageContentType)
            || string.IsNullOrWhiteSpace(character.ImageHash)
            || character.ImageFetchedAt == null
            || _mediaStorage == null)
            return false;
        try
        {
            return File.Exists(_mediaStorage.ResolvePath(character.ImageStorageKey));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private async Task<string?> GetCharacterMediaUrlAsync(JsonElement characterElement, string accessToken, CancellationToken cancellationToken)
    {
        var characterHref = GetNestedString(characterElement, "character", "href");
        if (!Uri.TryCreate(characterHref, UriKind.Absolute, out var characterUri)
            || characterUri.Scheme != Uri.UriSchemeHttps
            || !characterUri.Host.EndsWith(".api.blizzard.com", StringComparison.OrdinalIgnoreCase))
            return null;
        var mediaUri = new UriBuilder(characterUri) { Path = characterUri.AbsolutePath.TrimEnd('/') + "/character-media" }.Uri;
        using var document = await GetJsonAsync(mediaUri, accessToken, cancellationToken);
        return GetMediaAsset(document.RootElement, "avatar")
            ?? GetMediaAsset(document.RootElement, "inset")
            ?? GetMediaAsset(document.RootElement, "main");
    }

    private async Task<string?> GetCharacterRaceHrefAsync(JsonElement characterElement, string accessToken, CancellationToken cancellationToken)
    {
        var characterHref = GetNestedString(characterElement, "character", "href");
        if (!Uri.TryCreate(characterHref, UriKind.Absolute, out var characterUri)
            || characterUri.Scheme != Uri.UriSchemeHttps
            || !characterUri.Host.EndsWith(".api.blizzard.com", StringComparison.OrdinalIgnoreCase))
            return null;
        using var document = await GetJsonAsync(characterUri, accessToken, cancellationToken);
        return GetNestedString(document.RootElement, "playable_race", "key", "href");
    }

    private async Task<string?> TryGetCharacterRaceHrefAsync(JsonElement characterElement, string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            return await GetCharacterRaceHrefAsync(characterElement, accessToken, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogDebug(exception, "Character detail was unavailable while resolving race fallback");
            return null;
        }
    }

    private async Task<StoredCharacterImage?> DownloadAndStoreImageAsync(string? imageUrl, CancellationToken cancellationToken)
    {
        if (_mediaStorage == null
            || !Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !(uri.Host.EndsWith(".blizzard.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".worldofwarcraft.com", StringComparison.OrdinalIgnoreCase)))
            return null;
        using var response = await _httpClientFactory.CreateClient("battlenet").GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var contentType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        if (contentType is not ("image/png" or "image/jpeg" or "image/gif" or "image/webp")) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var stored = await _mediaStorage.PutAsync(stream, contentType, _mediaStorageSettings?.MaxBytes ?? 10 * 1024 * 1024, cancellationToken);
        return stored.Success ? new StoredCharacterImage(stored.StorageKey!, stored.ContentType!, stored.ContentHash!) : null;
    }

    private async Task ReconcileManualCharacterLinksAsync(
        BattleNetConnection connection,
        CancellationToken cancellationToken)
    {
        var manualCharacters = await _context.Characters
            .Where(character => character.OwnerUserId == connection.UserId && !character.IsExternal)
            .ToListAsync(cancellationToken);
        foreach (var identity in connection.ExternalIdentities.Where(identity => identity.CharacterId.HasValue))
        {
            var externalCharacter = await _context.Characters.FirstOrDefaultAsync(
                character => character.Id == identity.CharacterId && character.OwnerUserId == connection.UserId,
                cancellationToken);
            if (externalCharacter == null) continue;
            var matches = manualCharacters.Where(character => NamesMatch(character.Name, identity.DisplayName)).ToList();
            if (matches.Count != 1) continue;

            var manualCharacter = matches[0];
            if (manualCharacter.Id == externalCharacter.Id) continue;
            var duplicateTrackings = await _context.Trackings
                .Where(tracking => tracking.CharacterId == externalCharacter.Id)
                .ToListAsync(cancellationToken);
            var targetTrackingKeys = await _context.Trackings
                .Where(tracking => tracking.CharacterId == manualCharacter.Id)
                .Select(tracking => new { tracking.ContentId, tracking.Difficulty })
                .ToListAsync(cancellationToken);
            if (duplicateTrackings.Any(tracking => targetTrackingKeys.Any(target =>
                target.ContentId == tracking.ContentId && target.Difficulty == tracking.Difficulty))) continue;

            foreach (var tracking in duplicateTrackings) tracking.CharacterId = manualCharacter.Id;
            identity.CharacterId = manualCharacter.Id;
            externalCharacter.IsExternal = false;
            _context.Characters.Remove(externalCharacter);
        }
    }

    private async Task RemoveStaleExternalCharactersAsync(
        BattleNetConnection connection,
        CancellationToken cancellationToken)
    {
        var staleIdentities = connection.ExternalIdentities
            .Where(identity => identity.Status == "unavailable" && identity.CharacterId.HasValue)
            .ToList();
        foreach (var identity in staleIdentities)
        {
            var character = await _context.Characters.FirstOrDefaultAsync(
                candidate => candidate.Id == identity.CharacterId
                    && candidate.OwnerUserId == connection.UserId,
                cancellationToken);
            if (character == null)
            {
                _context.ExternalIdentities.Remove(identity);
                continue;
            }

            var hasProgress = await _context.Trackings.AnyAsync(
                tracking => tracking.CharacterId == character.Id,
                cancellationToken);
            if (hasProgress)
            {
                // Preserve local progress, but stop treating the stale provider row as external.
                character.IsExternal = false;
                identity.CharacterId = null;
            }
            else
            {
                _context.ExternalIdentities.Remove(identity);
                _context.Characters.Remove(character);
            }
        }
    }

    private async Task<BattleNetRosterSyncSummary> ReconcileSelectedRealmsAsync(
        BattleNetConnection connection,
        CancellationToken cancellationToken)
    {
        var selected = ReadSelectedRealms(connection.SelectedRealmsJson);
        if (selected == null)
            return new(0, 0, []);

        var removed = 0;
        var blocked = new List<string>();
        foreach (var identity in connection.ExternalIdentities
            .Where(identity => identity.EntityType == "character"
                && identity.CharacterId.HasValue
                && !selected.Contains(NormalizeRealm(identity.RealmSlug)))
            .ToList())
        {
            var character = await _context.Characters.FirstOrDefaultAsync(candidate =>
                candidate.Id == identity.CharacterId && candidate.OwnerUserId == connection.UserId, cancellationToken);
            if (character == null)
            {
                _context.ExternalIdentities.Remove(identity);
                removed++;
                continue;
            }

            if (await HasCharacterReferencesAsync(character.Id, cancellationToken))
            {
                blocked.Add(BuildCharacterLabel(identity));
                identity.Status = "blocked";
                continue;
            }

            identity.CharacterId = null;
            identity.Status = "filtered";
            _context.Characters.Remove(character);
            removed++;
        }

        return new(removed, blocked.Count, blocked.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private async Task<bool> HasCharacterReferencesAsync(Guid characterId, CancellationToken cancellationToken)
    {
        return await _context.Trackings.AnyAsync(tracking => tracking.CharacterId == characterId, cancellationToken)
            || await _context.Goals.AnyAsync(goal => goal.PreferredCharacterId == characterId, cancellationToken)
            || await _context.Activities.AnyAsync(activity => activity.CharacterId == characterId, cancellationToken)
            || await _context.CharacterHubs.AnyAsync(hub => hub.CharacterId == characterId, cancellationToken)
            || await _context.MountSources.AnyAsync(source => source.CharacterId == characterId, cancellationToken)
            || await _context.Attempts.AnyAsync(attempt => attempt.CharacterId == characterId, cancellationToken)
            || await _context.MountOwnerships.AnyAsync(ownership => ownership.CharacterId == characterId, cancellationToken)
            || await _context.AppearanceOwnerships.AnyAsync(ownership => ownership.CharacterId == characterId, cancellationToken)
            || await _context.ReputationTracks.AnyAsync(track => track.CharacterId == characterId, cancellationToken);
    }

    private static HashSet<string>? ReadSelectedRealms(string? json)
    {
        if (json == null) return null;
        try
        {
            return JsonSerializer.Deserialize<string[]>(json)?.Select(NormalizeRealm).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string NormalizeRealm(string? realm) => realm?.Trim().ToLowerInvariant() ?? string.Empty;

    private static string BuildCharacterLabel(ExternalIdentity identity) =>
        $"{identity.DisplayName ?? "Unknown character"} ({identity.RealmSlug ?? "unknown realm"})";

    private static bool NamesMatch(string? left, string? right) =>
        NormalizeName(left) != null && string.Equals(NormalizeName(left), NormalizeName(right), StringComparison.Ordinal);

    private static string? NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim().Normalize(NormalizationForm.FormD);
        return new string(normalized.Where(character =>
            System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
    }

    private string? SelectRedirectUri(string? requested)
    {
        var allowed = _settings.RedirectUris
            .Concat(string.IsNullOrWhiteSpace(_settings.RedirectUri) ? [] : [_settings.RedirectUri])
            .Where(IsSafeRedirect)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (requested != null)
            return allowed.Contains(requested, StringComparer.Ordinal) ? requested : null;
        return allowed.FirstOrDefault();
    }

    private bool HasValidSettings() => !string.IsNullOrWhiteSpace(_settings.ClientId)
        && !string.IsNullOrWhiteSpace(_settings.ClientSecret)
        && new[] { "us", "eu", "kr", "tw" }.Contains(_settings.Region.Trim(), StringComparer.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(_settings.Locale);

    private Uri CreateApiUri(string path, string namespaceType) =>
        new Uri($"https://{_settings.Region}.api.blizzard.com{path}{QueryString.Create(
        [
            new KeyValuePair<string, string?>("namespace", $"{namespaceType}-{_settings.Region}"),
            new KeyValuePair<string, string?>("locale", _settings.Locale),
        ]).ToUriComponent()}");

    private static bool TryGetCharacterIdentity(
        JsonElement character,
        string accountId,
        out string externalId,
        out string? canonicalUrl)
    {
        canonicalUrl = GetNestedString(character, "character", "href");
        var protectedUrl = GetNestedString(character, "protected_character", "href");
        var protectedId = protectedUrl == null ? null : GetLastPathSegment(protectedUrl);
        var directId = GetScalar(character, "id");
        var stableId = protectedId ?? directId;
        if (string.IsNullOrWhiteSpace(stableId))
        {
            externalId = string.Empty;
            return false;
        }
        externalId = $"{accountId}:character:{stableId}";
        return true;
    }

    private static string? GetLastPathSegment(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;
        var segment = uri.AbsolutePath.Trim('/').Split('/').LastOrDefault();
        return string.IsNullOrWhiteSpace(segment) ? null : segment;
    }

    private static string? GetNestedString(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var segment in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
                return null;
        }
        return current.ValueKind == JsonValueKind.String ? NormalizePresentationValue(current.GetString(), 200) : null;
    }

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static string? GetScalar(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)
            || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
    }

    private static int? GetInt32(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt32(out var result) ? result : null;

    private static string? GetMediaAsset(JsonElement root, string key)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string? fallback = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var value = GetString(asset, "value");
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (string.Equals(GetString(asset, "key"), key, StringComparison.OrdinalIgnoreCase)) return value;
            fallback ??= value;
        }
        return fallback;
    }

    private static IReadOnlySet<string> GetCollectionIds(JsonElement root, string property)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!root.TryGetProperty(property, out var values) || values.ValueKind != JsonValueKind.Array) return ids;
        foreach (var value in values.EnumerateArray())
        {
            var id = GetScalar(value, "id") ?? (value.TryGetProperty("mount", out var mount) ? GetScalar(mount, "id") : null);
            if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
        }
        return ids;
    }

    private static bool IsSafeRedirect(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.Fragment)
        && !string.IsNullOrEmpty(uri.Host);

    private static string? NormalizePresentationValue(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, maxLength)];

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record StoredCharacterImage(string StorageKey, string ContentType, string ContentHash);

    private sealed class BattleNetReconnectRequiredException : Exception;

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private static BattleNetConnectionResponse ToResponse(BattleNetConnection connection) => new(
        connection.Id,
        connection.BattleNetAccountId,
        connection.BattleTag,
        connection.Region,
        connection.Locale,
        connection.Status,
        connection.Status == ActiveStatus && connection.AccessTokenExpiresAt > DateTime.UtcNow,
        connection.AccessTokenExpiresAt,
        connection.LastSyncedAt,
        connection.LastErrorAt,
        connection.LastErrorCode,
        ReadSelectedRealms(connection.SelectedRealmsJson)?.OrderBy(realm => realm, StringComparer.OrdinalIgnoreCase).ToArray()
            ?? connection.ExternalIdentities.Select(identity => NormalizeRealm(identity.RealmSlug)).Where(realm => realm.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(realm => realm, StringComparer.OrdinalIgnoreCase).ToArray(),
        connection.ExternalIdentities.Select(identity => NormalizeRealm(identity.RealmSlug)).Where(realm => realm.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(realm => realm, StringComparer.OrdinalIgnoreCase).ToArray(),
        connection.WowAccounts.OrderBy(account => account.ExternalId, StringComparer.Ordinal)
            .Select(account => new BattleNetWowAccountResponse(
                account.Id,
                account.ExternalId,
                account.Region,
                account.Status,
                account.ExternalIdentities.Where(identity => identity.Status is not ("filtered" or "merged")).OrderBy(identity => identity.DisplayName ?? identity.ExternalId, StringComparer.Ordinal)
                    .Select(identity => new BattleNetCharacterResponse(
                        identity.Id,
                        identity.CharacterId,
                        identity.ExternalId,
                        identity.DisplayName,
                        identity.RealmSlug,
                        identity.Faction,
                        identity.ClassName,
                        identity.RaceName,
                        identity.Level,
                        identity.Status,
                        identity.LastSeenAt)).ToArray())).ToArray());
}
