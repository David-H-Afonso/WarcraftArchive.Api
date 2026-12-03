using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Tests;

public sealed class HouseholdIntegrationServiceTests : IAsyncLifetime
{
    private const string RedirectUri = "https://household.example/api/integrations/callback/warcraft-archive";
    private const string Verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly HouseholdIntegrationSettings _settings = new()
    {
        ClientId = "household",
        RedirectUris = [RedirectUri, "http://localhost:5019/integrations/callback/warcraft-archive"],
        AccessTokenMinutes = 15,
        RefreshTokenDays = 30,
        AuthorizationCodeMinutes = 5,
    };

    private Guid _userAId;
    private Guid _userBId;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();

        var userA = CreateUser("a@example.test", "User A");
        var userB = CreateUser("b@example.test", "User B");
        _userAId = userA.Id;
        _userBId = userB.Id;
        context.Users.AddRange(userA, userB);
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task Authorize_RequiresExactRegisteredRedirect()
    {
        await using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.AuthorizeAsync(_userAId, CreateAuthorizeRequest(RedirectUri + "/"));

        Assert.Null(result.RedirectUrl);
        Assert.Equal("invalid_request", result.Error);
        Assert.Empty(await context.HouseholdConnections.ToListAsync());
    }

    [Fact]
    public async Task AuthorizationCode_RequiresPkceS256_AndIsSingleUse()
    {
        var code = await AuthorizeAndGetCodeAsync(_userAId);

        await using (var wrongContext = CreateContext())
        {
            var wrongResult = await CreateService(wrongContext).TokenAsync(CreateCodeExchange(code, Verifier + "wrong"));
            Assert.Equal("invalid_grant", wrongResult.Error);
        }

        HouseholdTokenResponse firstResponse;
        await using (var exchangeContext = CreateContext())
        {
            var firstResult = await CreateService(exchangeContext).TokenAsync(CreateCodeExchange(code, Verifier));
            firstResponse = Assert.IsType<HouseholdTokenResponse>(firstResult.Response);
        }

        await using (var reuseContext = CreateContext())
        {
            var reused = await CreateService(reuseContext).TokenAsync(CreateCodeExchange(code, Verifier));
            Assert.Equal("invalid_grant", reused.Error);
        }

        Assert.StartsWith("wai_", firstResponse.AccessToken);
        Assert.StartsWith("wir_", firstResponse.RefreshToken);
    }

    [Fact]
    public async Task Authorization_RejectsPlainPkceAndUnknownScopes()
    {
        await using var context = CreateContext();
        var service = CreateService(context);
        var plain = CreateAuthorizeRequest() with { CodeChallengeMethod = "plain" };
        var unknownScope = CreateAuthorizeRequest() with { Scopes = ["profile.read", "admin.read"] };

        var plainResult = await service.AuthorizeAsync(_userAId, plain);
        var scopeResult = await service.AuthorizeAsync(_userAId, unknownScope);

        Assert.Contains("error=invalid_request", plainResult.RedirectUrl);
        Assert.Contains("error=invalid_scope", scopeResult.RedirectUrl);
        Assert.Equal(1, CountQueryParameter(plainResult.RedirectUrl!, "state"));
    }

    [Fact]
    public async Task TrackingStatusWriteScope_IsIssuedAndRequired()
    {
        var writePair = await AuthorizeAndExchangeAsync(_userAId, [HouseholdScopes.TrackingStatusWrite]);
        var readPair = await AuthorizeAndExchangeAsync(_userAId);

        await using var context = CreateContext();
        var service = CreateService(context);
        var writeAuthentication = await service.AuthenticateAccessTokenAsync(
            writePair.AccessToken,
            HouseholdScopes.TrackingStatusWrite);
        var readAuthentication = await service.AuthenticateAccessTokenAsync(
            readPair.AccessToken,
            HouseholdScopes.TrackingStatusWrite);

        Assert.NotNull(writeAuthentication);
        Assert.Contains(HouseholdScopes.TrackingStatusWrite, writeAuthentication.Scopes);
        Assert.Contains(HouseholdScopes.TrackingStatusWrite, writePair.Scope);
        Assert.Null(readAuthentication);
    }

    [Fact]
    public async Task Refresh_Rotates_AndReuseRevokesOnlyThatTokenFamily()
    {
        var firstPair = await AuthorizeAndExchangeAsync(_userAId);
        HouseholdTokenResponse rotatedPair;
        await using (var rotateContext = CreateContext())
        {
            var result = await CreateService(rotateContext).TokenAsync(new HouseholdTokenRequest
            {
                GrantType = "refresh_token",
                ClientId = "household",
                RefreshToken = firstPair.RefreshToken,
            });
            rotatedPair = Assert.IsType<HouseholdTokenResponse>(result.Response);
            Assert.NotEqual(firstPair.RefreshToken, rotatedPair.RefreshToken);
        }

        await using (var reuseContext = CreateContext())
        {
            var reuse = await CreateService(reuseContext).TokenAsync(new HouseholdTokenRequest
            {
                GrantType = "refresh_token",
                ClientId = "household",
                RefreshToken = firstPair.RefreshToken,
            });
            Assert.Equal("invalid_grant", reuse.Error);
        }

        await using (var accessContext = CreateContext())
        {
            var authentication = await CreateService(accessContext)
                .AuthenticateAccessTokenAsync(rotatedPair.AccessToken, HouseholdScopes.DashboardRead);
            Assert.Null(authentication);
        }
    }

    [Fact]
    public async Task Revoke_IsIdempotent_AndRevokesOnlyIdentifiedConnection()
    {
        var userAPair = await AuthorizeAndExchangeAsync(_userAId);
        var userBPair = await AuthorizeAndExchangeAsync(_userBId);

        await using (var revokeContext = CreateContext())
        {
            var service = CreateService(revokeContext);
            var request = new HouseholdRevokeRequest { Token = userAPair.AccessToken, TokenTypeHint = "access_token" };
            await service.RevokeAsync(request);
            await service.RevokeAsync(request);
            await service.RevokeAsync(new HouseholdRevokeRequest { Token = "unknown-token" });
        }

        await using var verifyContext = CreateContext();
        var verifyService = CreateService(verifyContext);
        Assert.Null(await verifyService.AuthenticateAccessTokenAsync(userAPair.AccessToken, null));
        Assert.NotNull(await verifyService.AuthenticateAccessTokenAsync(userBPair.AccessToken, null));
    }

    [Fact]
    public async Task PersistentGrant_CanBeRenewedRepeatedly_AndRevoked()
    {
        var pair = await AuthorizeAndExchangeAsync(_userAId);
        var request = new HouseholdTokenRequest
        {
            GrantType = "refresh_token", ClientId = "household", RefreshToken = pair.RefreshToken, PersistentRefreshGrant = true,
        };
        await using (var context = CreateContext())
        {
            var promotion = await CreateService(context).TokenAsync(request);
            Assert.True(Assert.IsType<HouseholdTokenResponse>(promotion.Response).PersistentRefreshGrant);
        }
        await using (var context = CreateContext())
        {
            var service = CreateService(context);
            var repeat = await service.TokenAsync(request with { PersistentRefreshGrant = false });
            var latest = Assert.IsType<HouseholdTokenResponse>(repeat.Response);
            Assert.True(latest.PersistentRefreshGrant);
            Assert.Equal(pair.RefreshToken, latest.RefreshToken);
            Assert.NotEqual(pair.AccessToken, latest.AccessToken);
            Assert.Equal(DateTime.MaxValue, (await context.HouseholdRefreshTokens.SingleAsync()).ExpiresAt);
            await service.RevokeAsync(new HouseholdRevokeRequest { Token = pair.RefreshToken, TokenTypeHint = "refresh_token" });
        }
        await using var revokedContext = CreateContext();
        Assert.Equal("invalid_grant", (await CreateService(revokedContext).TokenAsync(request)).Error);
    }

    [Fact]
    public async Task ConnectionIdentityAndQuickStatus_AreIsolatedToConnectedUser()
    {
        await SeedTrackingAsync(_userAId, "A");
        await SeedTrackingAsync(_userBId, "B");
        await SeedCrossOwnerTrackingAsync(_userAId, _userBId);
        var pair = await AuthorizeAndExchangeAsync(_userAId);

        HouseholdAccessAuthentication authentication;
        await using (var accessContext = CreateContext())
        {
            authentication = Assert.IsType<HouseholdAccessAuthentication>(
                await CreateService(accessContext)
                    .AuthenticateAccessTokenAsync(pair.AccessToken, HouseholdScopes.DashboardRead));
        }

        await using var dashboardContext = CreateContext();
        var dashboardService = new DashboardService(dashboardContext);
        var status = await dashboardService.GetQuickStatusAsync(authentication.UserId);
        var weekly = await dashboardService.GetWeeklyAsync(authentication.UserId);
        Assert.Equal(_userAId, authentication.UserId);
        Assert.Equal(1, status.Total);
        Assert.Single(weekly.Items);
    }

    [Fact]
    public async Task HouseholdStatusUpdate_IsOwnerScopedAndReturnsCanonicalDetail()
    {
        var ownTrackingId = await SeedTrackingAsync(
            _userAId,
            "A",
            Frequency.Weekly,
            TrackingStatus.NotStarted);
        var userBTrackingId = await SeedTrackingAsync(
            _userBId,
            "B",
            Frequency.Weekly,
            TrackingStatus.NotStarted);
        var mixedTrackingId = await SeedCrossOwnerTrackingAsync(_userAId, _userBId);
        var reverseMixedTrackingId = await SeedCrossOwnerTrackingAsync(_userBId, _userAId);

        await using var context = CreateContext();
        var service = new TrackingService(context);
        var ownResult = await service.UpdateHouseholdStatusAsync(
            ownTrackingId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.Pending));
        var userBResult = await service.UpdateHouseholdStatusAsync(
            userBTrackingId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.Pending));
        var mixedResult = await service.UpdateHouseholdStatusAsync(
            mixedTrackingId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.Pending));
        var reverseMixedResult = await service.UpdateHouseholdStatusAsync(
            reverseMixedTrackingId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.Pending));

        var detail = Assert.IsType<HouseholdTrackingStatusDetail>(ownResult.Detail);
        Assert.Null(ownResult.Error);
        Assert.Equal(ownTrackingId, detail.Id);
        Assert.NotEqual(Guid.Empty, detail.CharacterId);
        Assert.Equal("Character A", detail.CharacterName);
        Assert.Equal("Mage", detail.CharacterClass);
        Assert.NotEqual(Guid.Empty, detail.ContentId);
        Assert.Equal("Raid A", detail.ContentName);
        Assert.Equal("Test", detail.Expansion);
        Assert.Equal((int)DifficultyFlags.Normal, detail.Difficulty);
        Assert.Equal("Normal", detail.DifficultyLabel);
        Assert.Equal("Pending", detail.StatusLabel);
        Assert.Equal("Weekly", detail.Period);
        Assert.Equal((int)Frequency.Weekly, detail.Frequency);

        var json = JsonSerializer.Serialize(detail, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(ownTrackingId, root.GetProperty("id").GetGuid());
        Assert.Equal("Character A", root.GetProperty("characterName").GetString());
        Assert.Equal("Raid A", root.GetProperty("contentName").GetString());
        Assert.Equal((int)DifficultyFlags.Normal, root.GetProperty("difficulty").GetInt32());
        Assert.Equal((int)Frequency.Weekly, root.GetProperty("frequency").GetInt32());
        Assert.Equal((int)TrackingStatus.Pending, root.GetProperty("status").GetInt32());
        Assert.True(root.TryGetProperty("lastCompletedAt", out _));
        Assert.True(root.TryGetProperty("updatedAt", out _));
        Assert.Null(userBResult.Detail);
        Assert.Null(userBResult.Error);
        Assert.Null(mixedResult.Detail);
        Assert.Null(mixedResult.Error);
        Assert.Null(reverseMixedResult.Detail);
        Assert.Null(reverseMixedResult.Error);
    }

    [Fact]
    public async Task HouseholdStatusUpdate_EnforcesTransitionsAndFrequencySpecificStatuses()
    {
        var weeklyId = await SeedTrackingAsync(
            _userAId,
            "Weekly",
            Frequency.Weekly,
            TrackingStatus.NotStarted);
        var dailyId = await SeedTrackingAsync(
            _userAId,
            "Daily",
            Frequency.Daily,
            TrackingStatus.Finished);

        await using var context = CreateContext();
        var service = new TrackingService(context);

        await AssertTransitionAsync(service, weeklyId, TrackingStatus.Pending);
        await AssertTransitionAsync(service, weeklyId, TrackingStatus.InProgress);
        var finished = await AssertTransitionAsync(service, weeklyId, TrackingStatus.Finished);
        Assert.NotNull(finished.LastCompletedAt);
        await AssertTransitionAsync(service, weeklyId, TrackingStatus.LastWeek);
        await AssertTransitionAsync(service, weeklyId, TrackingStatus.NotStarted);

        var invalidSkip = await service.UpdateHouseholdStatusAsync(
            weeklyId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.Finished));
        Assert.Null(invalidSkip.Detail);
        Assert.Equal("Transition from NotStarted to Finished is not allowed.", invalidSkip.Error);

        var invalidEnum = await service.UpdateHouseholdStatusAsync(
            weeklyId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest((TrackingStatus)99));
        Assert.Null(invalidEnum.Detail);
        Assert.Equal("Unknown tracking status.", invalidEnum.Error);

        var invalidLastDay = await service.UpdateHouseholdStatusAsync(
            weeklyId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.LastDay));
        Assert.Null(invalidLastDay.Detail);
        Assert.Equal("LastDay status is only valid for Daily trackings.", invalidLastDay.Error);

        var invalidLastWeek = await service.UpdateHouseholdStatusAsync(
            dailyId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(TrackingStatus.LastWeek));
        Assert.Null(invalidLastWeek.Detail);
        Assert.Equal("LastWeek status is only valid for Weekly trackings.", invalidLastWeek.Error);

        await AssertTransitionAsync(service, dailyId, TrackingStatus.LastDay);
        await AssertTransitionAsync(service, dailyId, TrackingStatus.LastDay);
        await AssertTransitionAsync(service, dailyId, TrackingStatus.Finished);
        await AssertTransitionAsync(service, dailyId, TrackingStatus.InProgress);
    }

    [Fact]
    public async Task StoredCredentials_AreHashesNotRawValues()
    {
        var pair = await AuthorizeAndExchangeAsync(_userAId);
        await using var context = CreateContext();
        var accessHashes = await context.HouseholdAccessTokens.Select(token => token.TokenHash).ToListAsync();
        var refreshHashes = await context.HouseholdRefreshTokens.Select(token => token.TokenHash).ToListAsync();

        Assert.Contains(HashCredential(pair.AccessToken), accessHashes);
        Assert.Contains(HashCredential(pair.RefreshToken), refreshHashes);
        Assert.DoesNotContain(pair.AccessToken, accessHashes);
        Assert.DoesNotContain(pair.RefreshToken, refreshHashes);
        Assert.All(await context.HouseholdAccessTokens.ToListAsync(), token => Assert.Equal(64, token.TokenHash.Length));
        Assert.All(await context.HouseholdRefreshTokens.ToListAsync(), token => Assert.Equal(64, token.TokenHash.Length));
    }

    private async Task<string> AuthorizeAndGetCodeAsync(
        Guid userId,
        IReadOnlyList<string>? scopes = null)
    {
        await using var context = CreateContext();
        var result = await CreateService(context).AuthorizeAsync(userId, CreateAuthorizeRequest(scopes: scopes));
        Assert.Null(result.Error);
        return GetQueryParameter(Assert.IsType<string>(result.RedirectUrl), "code");
    }

    private async Task<HouseholdTokenResponse> AuthorizeAndExchangeAsync(
        Guid userId,
        IReadOnlyList<string>? scopes = null)
    {
        var code = await AuthorizeAndGetCodeAsync(userId, scopes);
        await using var context = CreateContext();
        var result = await CreateService(context).TokenAsync(CreateCodeExchange(code, Verifier));
        return Assert.IsType<HouseholdTokenResponse>(result.Response);
    }

    private async Task<Guid> SeedTrackingAsync(
        Guid ownerId,
        string suffix,
        Frequency frequency = Frequency.Weekly,
        TrackingStatus status = TrackingStatus.Pending)
    {
        await using var context = CreateContext();
        var character = new Character { Name = $"Character {suffix}", Class = "Mage", OwnerUserId = ownerId };
        var content = new Content { Name = $"Raid {suffix}", Expansion = "Test", OwnerUserId = ownerId };
        var tracking = new Tracking
        {
            Character = character,
            Content = content,
            Difficulty = DifficultyFlags.Normal,
            Frequency = frequency,
            Status = status,
        };
        context.Trackings.Add(tracking);
        await context.SaveChangesAsync();
        return tracking.Id;
    }

    private async Task<Guid> SeedCrossOwnerTrackingAsync(Guid characterOwnerId, Guid contentOwnerId)
    {
        await using var context = CreateContext();
        var tracking = new Tracking
        {
            Character = new Character { Name = "Mixed owner character", Class = "Mage", OwnerUserId = characterOwnerId },
            Content = new Content { Name = "Mixed owner raid", Expansion = "Test", OwnerUserId = contentOwnerId },
            Difficulty = DifficultyFlags.Heroic,
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.InProgress,
        };
        context.Trackings.Add(tracking);
        await context.SaveChangesAsync();
        return tracking.Id;
    }

    private HouseholdIntegrationService CreateService(AppDbContext context) => new(
        context,
        Options.Create(_settings),
        NullLogger<HouseholdIntegrationService>.Instance);

    private AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite(_connection)
        .Options);

    private static User CreateUser(string email, string userName) => new()
    {
        Email = email,
        UserName = userName,
        PasswordHash = "not-a-real-password-hash",
        IsActive = true,
    };

    private static HouseholdAuthorizeRequest CreateAuthorizeRequest(
        string redirectUri = RedirectUri,
        IReadOnlyList<string>? scopes = null) => new()
    {
        ClientId = "household",
        RedirectUri = redirectUri,
        State = "state-value",
        CodeChallenge = CreateChallenge(Verifier),
        CodeChallengeMethod = "S256",
        Scopes = scopes ?? [HouseholdScopes.ProfileRead, HouseholdScopes.DashboardRead],
        Approved = true,
    };

    private static HouseholdTokenRequest CreateCodeExchange(string code, string verifier) => new()
    {
        GrantType = "authorization_code",
        ClientId = "household",
        RedirectUri = RedirectUri,
        Code = code,
        CodeVerifier = verifier,
    };

    private static string CreateChallenge(string verifier) => Base64UrlEncode(
        SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string HashCredential(string credential) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential))).ToLowerInvariant();

    private static string GetQueryParameter(string url, string name)
    {
        var query = new Uri(url).Query.TrimStart('?');
        var pair = query.Split('&')
            .Select(part => part.Split('=', 2))
            .Single(parts => Uri.UnescapeDataString(parts[0]) == name);
        return Uri.UnescapeDataString(pair[1]);
    }

    private static int CountQueryParameter(string url, string name) =>
        new Uri(url).Query.TrimStart('?').Split('&')
            .Count(part => Uri.UnescapeDataString(part.Split('=', 2)[0]) == name);

    private async Task<HouseholdTrackingStatusDetail> AssertTransitionAsync(
        TrackingService service,
        Guid trackingId,
        TrackingStatus status)
    {
        var result = await service.UpdateHouseholdStatusAsync(
            trackingId,
            _userAId,
            new UpdateHouseholdTrackingStatusRequest(status));
        Assert.Null(result.Error);
        var detail = Assert.IsType<HouseholdTrackingStatusDetail>(result.Detail);
        Assert.Equal((int)status, detail.Status);
        return detail;
    }
}
