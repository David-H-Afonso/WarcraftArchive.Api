using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;
using WarcraftArchive.Api.Infrastructure.ExternalServices;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class BattleNetConnectionTests
{
    private const string RedirectUri = "https://localhost:7220/api/integrations/battlenet/callback";

    [Fact]
    public async Task AuthorizationCallback_PersistsRosterByExternalId_AndRejectsReusedState()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User
        {
            Email = "battlenet@example.test",
            UserName = "Battle.net User",
            PasswordHash = "not-used",
            IsActive = true,
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var root = Path.Combine(Path.GetTempPath(), $"warcraftarchive-bn-keys-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var service = CreateService(context, new BattleNetHandler());
            var authorization = await service.CreateAuthorizationAsync(user.Id);
            Assert.NotNull(authorization);
            var query = QueryHelpers.ParseQuery(new Uri(authorization!.AuthorizationUrl).Query);
            Assert.Equal("S256", query["code_challenge_method"].ToString());
            Assert.NotEmpty(query["state"].ToString());

            var completed = await service.CompleteAuthorizationAsync(
                "one-time-code", query["state"].ToString());
            Assert.Null(completed.Error);
            Assert.Equal("account-1", completed.Connection?.AccountId);
            Assert.Equal("us", completed.Connection?.Region);
            Assert.Equal("en_US", completed.Connection?.Locale);
            Assert.Single(await context.BattleNetConnections.ToListAsync());
            Assert.Single(await context.WowAccounts.ToListAsync());
            var storedConnection = await context.BattleNetConnections.SingleAsync();
            Assert.DoesNotContain("opaque-access-token", storedConnection.AccessTokenProtected, StringComparison.Ordinal);
            var identity = await context.ExternalIdentities.SingleAsync();
            Assert.Equal("account-1:character:10-20", identity.ExternalId);
            Assert.Equal("Char One", identity.DisplayName);
            var localCharacterId = identity.CharacterId;

            var reused = await service.CompleteAuthorizationAsync("another-code", query["state"].ToString());
            Assert.Equal("invalid_state", reused.Error);

            var secondAuthorization = await service.CreateAuthorizationAsync(user.Id);
            var secondQuery = QueryHelpers.ParseQuery(new Uri(secondAuthorization!.AuthorizationUrl).Query);
            var reconnected = await service.CompleteAuthorizationAsync("second-code", secondQuery["state"].ToString());
            Assert.Null(reconnected.Error);
            Assert.Equal(localCharacterId, await context.ExternalIdentities.Select(candidate => candidate.CharacterId).SingleAsync());
            Assert.Single(await context.Characters.ToListAsync());
            Assert.Single(await context.ExternalIdentities.ToListAsync());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RealmFilterRemovesOnlyExternalCharactersWithoutProgress()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User { Email = "realm-filter@example.test", UserName = "Realm Filter", PasswordHash = "hash", IsActive = true };
        var bnet = new WarcraftArchive.Api.Domain.Entities.Integrations.BattleNetConnection
        {
            User = user,
            BattleNetAccountId = "account-1",
            Region = "us",
            Locale = "en_US",
            Status = "active",
            SelectedRealmsJson = "[\"illidan\"]",
        };
        var keep = new Character { OwnerUserId = user.Id, Name = "Keep", Class = "Mage", IsExternal = true };
        var remove = new Character { OwnerUserId = user.Id, Name = "Remove", Class = "Mage", IsExternal = true };
        var keepIdentity = new WarcraftArchive.Api.Domain.Entities.Integrations.ExternalIdentity { Connection = bnet, Character = keep, ExternalId = "account-1:keep", RealmSlug = "illidan", DisplayName = "Keep", Status = "active" };
        var removeIdentity = new WarcraftArchive.Api.Domain.Entities.Integrations.ExternalIdentity { Connection = bnet, Character = remove, ExternalId = "account-1:remove", RealmSlug = "barthilas", DisplayName = "Remove", Status = "active" };
        context.AddRange(user, bnet, keep, remove, keepIdentity, removeIdentity);
        await context.SaveChangesAsync();

        var service = CreateService(context, new BattleNetHandler());
        var result = await service.SetSelectedRealmsAsync(user.Id, ["illidan"]);

        Assert.NotNull(result);
        Assert.Equal(["illidan"], result!.SelectedRealms);
    }

    [Fact]
    public async Task RealmFilterDuringRefreshRemovesCleanCharactersAndKeepsFilteredIdentityAvailable()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User { Email = "realm-sync@example.test", UserName = "Realm Sync", PasswordHash = "hash", IsActive = true };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var service = CreateService(context, new BattleNetHandler { IncludeSecondRealmCharacter = true });
        var authorization = await service.CreateAuthorizationAsync(user.Id);
        var query = QueryHelpers.ParseQuery(new Uri(authorization!.AuthorizationUrl).Query);
        await service.CompleteAuthorizationAsync("one-time-code", query["state"].ToString());

        await service.SetSelectedRealmsAsync(user.Id, ["illidan"]);
        Assert.Equal(2, await context.ExternalIdentities.CountAsync());
        Assert.Equal(2, await context.Characters.CountAsync());
        var result = await service.SyncRosterAsync(user.Id);

        Assert.True(result.Succeeded);
        Assert.Equal(1, result.Summary?.RemovedCharacters);
        Assert.Equal(0, result.Summary?.BlockedCharacters);
        Assert.Single(await context.Characters.Where(character => character.IsExternal).ToListAsync());
        Assert.Contains(await context.ExternalIdentities.Select(identity => identity.Status).ToListAsync(), status => status == "filtered");
        Assert.Contains("barthilas", result.Connection!.AvailableRealms);
        Assert.DoesNotContain(result.Connection.Accounts.SelectMany(account => account.Characters), character => character.RealmSlug == "barthilas");
    }

    [Fact]
    public async Task RealmFilterDuringRefreshReportsCharactersWithSavedProgressAsBlocked()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User { Email = "realm-blocked@example.test", UserName = "Realm Blocked", PasswordHash = "hash", IsActive = true };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var service = CreateService(context, new BattleNetHandler { IncludeSecondRealmCharacter = true });
        var authorization = await service.CreateAuthorizationAsync(user.Id);
        var query = QueryHelpers.ParseQuery(new Uri(authorization!.AuthorizationUrl).Query);
        await service.CompleteAuthorizationAsync("one-time-code", query["state"].ToString());
        var blocked = await context.Characters.SingleAsync(character => character.Name == "Second Character");
        var content = new Content { OwnerUserId = user.Id, Name = "Saved progress", Expansion = "Test", AllowedDifficulties = (int)DifficultyFlags.Normal };
        context.Contents.Add(content);
        context.Trackings.Add(new Tracking { CharacterId = blocked.Id, Content = content, Difficulty = DifficultyFlags.Normal, Frequency = Frequency.Weekly, Status = TrackingStatus.InProgress });
        await context.SaveChangesAsync();

        await service.SetSelectedRealmsAsync(user.Id, ["illidan"]);
        var result = await service.SyncRosterAsync(user.Id);

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.Summary?.RemovedCharacters);
        Assert.Equal(1, result.Summary?.BlockedCharacters);
        Assert.Contains("Second Character (barthilas)", result.Summary!.BlockedCharacterNames);
        Assert.True((await context.Characters.SingleAsync(character => character.Id == blocked.Id)).IsExternal);
    }

    [Fact]
    public async Task Disconnect_RemovesExternalConnection_ButPreservesLocalProgress()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User
        {
            Email = "disconnect@example.test",
            UserName = "Disconnect User",
            PasswordHash = "not-used",
            IsActive = true,
        };
        var content = new Content
        {
            Name = "Manual content",
            Expansion = "The War Within",
            OwnerUserId = user.Id,
            AllowedDifficulties = (int)DifficultyFlags.Normal,
        };
        var service = CreateService(context, new BattleNetHandler());
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var authorization = await service.CreateAuthorizationAsync(user.Id);
        var query = QueryHelpers.ParseQuery(new Uri(authorization!.AuthorizationUrl).Query);
        await service.CompleteAuthorizationAsync("one-time-code", query["state"].ToString());
        var externalCharacter = await context.Characters.SingleAsync();
        context.Contents.Add(content);
        context.Trackings.Add(new Tracking
        {
            CharacterId = externalCharacter.Id,
            Content = content,
            Difficulty = DifficultyFlags.Normal,
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.Finished,
            Comment = "Keep this progress",
        });
        await context.SaveChangesAsync();

        Assert.True(await service.DisconnectAsync(user.Id));

        Assert.Empty(await context.BattleNetConnections.ToListAsync());
        Assert.Empty(await context.WowAccounts.ToListAsync());
        Assert.Empty(await context.ExternalIdentities.ToListAsync());
        var preservedCharacter = await context.Characters.SingleAsync();
        Assert.False(preservedCharacter.IsExternal);
        var preservedTracking = await context.Trackings.SingleAsync();
        Assert.Equal(TrackingStatus.Finished, preservedTracking.Status);
        Assert.Equal("Keep this progress", preservedTracking.Comment);
    }

    [Fact]
    public async Task SyncRoster_WhenTokenExpired_ReturnsReconnectWithoutDeletingRoster()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User
        {
            Email = "expired@example.test",
            UserName = "Expired User",
            PasswordHash = "not-used",
            IsActive = true,
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var service = CreateService(context, new BattleNetHandler());
        var authorization = await service.CreateAuthorizationAsync(user.Id);
        var query = QueryHelpers.ParseQuery(new Uri(authorization!.AuthorizationUrl).Query);
        await service.CompleteAuthorizationAsync("one-time-code", query["state"].ToString());
        var stored = await context.BattleNetConnections.SingleAsync();
        stored.AccessTokenExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync();

        var result = await service.SyncRosterAsync(user.Id);

        Assert.False(result.Succeeded);
        Assert.Equal("needs_reconnect", result.Error);
        Assert.Single(await context.ExternalIdentities.ToListAsync());
        Assert.Equal("needs_reconnect", await context.BattleNetConnections
            .Where(candidate => candidate.UserId == user.Id)
            .Select(candidate => candidate.Status).SingleAsync());
    }

    [Fact]
    public async Task ConnectionRead_ReconcilesUniqueManualDuplicateWithoutDroppingProgress()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = new User
        {
            Email = "reconcile@example.test",
            UserName = "Reconcile User",
            PasswordHash = "not-used",
            IsActive = true,
        };
        var content = new Content
        {
            Name = "Manual progress",
            Expansion = "The War Within",
            OwnerUserId = user.Id,
            AllowedDifficulties = (int)DifficultyFlags.Normal,
        };
        var manualCharacter = new Character
        {
            OwnerUserId = user.Id,
            Name = "Same Name",
            Class = "Druid",
            Level = 80,
            IsExternal = false,
        };
        var externalCharacter = new Character
        {
            OwnerUserId = user.Id,
            Name = "Same Name",
            Class = "Druida",
            Level = 2,
            IsExternal = true,
        };
        var battleNetConnection = new WarcraftArchive.Api.Domain.Entities.Integrations.BattleNetConnection
        {
            User = user,
            UserId = user.Id,
            BattleNetAccountId = "account-reconcile",
            Region = "us",
            Locale = "en_US",
            Status = "active",
            AccessTokenProtected = "protected",
            AccessTokenExpiresAt = DateTime.UtcNow.AddHours(1),
        };
        var identity = new WarcraftArchive.Api.Domain.Entities.Integrations.ExternalIdentity
        {
            Connection = battleNetConnection,
            Character = externalCharacter,
            EntityType = "character",
            ExternalId = "account-reconcile:character:1-2",
            DisplayName = "Same Name",
            Status = "active",
            LastSeenAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(30),
        };
        context.AddRange(user, content, manualCharacter, externalCharacter, battleNetConnection, identity);
        await context.SaveChangesAsync();
        context.Trackings.Add(new Tracking
        {
            CharacterId = manualCharacter.Id,
            ContentId = content.Id,
            Difficulty = DifficultyFlags.Normal,
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.Finished,
            Comment = "Preserve me",
        });
        await context.SaveChangesAsync();

        var service = CreateService(context, new BattleNetHandler());
        var result = await service.GetConnectionAsync(user.Id);

        Assert.NotNull(result);
        Assert.Single(await context.Characters.Where(character => character.Name == "Same Name").ToListAsync());
        Assert.Equal(manualCharacter.Id, await context.ExternalIdentities.Select(candidate => candidate.CharacterId).SingleAsync());
        Assert.Equal("Preserve me", await context.Trackings.Select(tracking => tracking.Comment).SingleAsync());
    }

    private static BattleNetService CreateService(AppDbContext context, BattleNetHandler handler)
    {
        var keyPath = Path.Combine(Path.GetTempPath(), $"warcraftarchive-bn-protection-{Guid.NewGuid():N}");
        Directory.CreateDirectory(keyPath);
        var protection = DataProtectionProvider.Create(new DirectoryInfo(keyPath), builder => builder.SetApplicationName("WarcraftArchive.Tests"));
        return new BattleNetService(
            context,
            new TestHttpClientFactory(handler),
            Options.Create(new BattleNetSettings
            {
                ClientId = "test-client",
                ClientSecret = "test-secret",
                RedirectUri = RedirectUri,
                RedirectUris = [RedirectUri],
                Region = "us",
                Locale = "en_US",
            }),
            protection,
            TimeProvider.System,
            NullLogger<BattleNetService>.Instance,
            new MountService(context, TimeProvider.System));
    }

    private static async Task<SqliteConnection> OpenConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<AppDbContext> CreateContextAsync(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private sealed class TestHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class BattleNetHandler : HttpMessageHandler
    {
        public bool IncludeSecondRealmCharacter { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath == "/token")
            {
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.Contains("code_verifier=", body, StringComparison.Ordinal);
                return Json("{\"access_token\":\"opaque-access-token\",\"expires_in\":3600}");
            }
            if (request.RequestUri?.AbsolutePath == "/userinfo")
                return Json("{\"sub\":\"account-1\",\"battletag\":\"DisplayTag\"}");
            if (request.RequestUri?.AbsolutePath == "/profile/user/wow")
            {
                var second = IncludeSecondRealmCharacter
                    ? ",\n                      {\"id\":\"20-30\",\"character\":{\"href\":\"https://us.api.blizzard.com/profile/wow/character/barthilas/second-character?namespace=profile-us\"},\"name\":\"Second Character\",\"realm\":{\"slug\":\"barthilas\"},\"level\":80}"
                    : string.Empty;
                return Json("""
                    {"wow_accounts":[{"id":"account-1","characters":[
                      {"character":{"href":"https://us.api.blizzard.com/profile/wow/character/illidan/char-one?namespace=profile-us"},"protected_character":{"href":"https://us.api.blizzard.com/profile/user/wow/protected-character/10-20?namespace=profile-us"},"name":"Char One","realm":{"slug":"illidan"},"level":80}__SECOND__
                    ]}]}
                    """.Replace("__SECOND__", second, StringComparison.Ordinal));
            }
            if (request.RequestUri?.AbsolutePath == "/profile/user/wow/collections/mounts")
                return Json("{\"mounts\":[{\"id\":1,\"name\":\"Soaring Skyterror\"}]}");
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json"),
        };
    }
}
