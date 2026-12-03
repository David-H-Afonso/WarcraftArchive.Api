using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Domain.Entities.Catalog;
using WarcraftArchive.Api.Infrastructure.ExternalServices;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Infrastructure.Storage;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class CatalogServiceTests
{
    [Fact]
    public async Task Sync_UsesClientCredentials_ParsesOfficialMountIndexAndIsIdempotent()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var handler = new GameDataHandler();
        var client = CreateClient(handler);
        var service = CreateService(context, client);

        var first = await service.SyncAsync("mount");
        var second = await service.SyncAsync("mount");

        Assert.Equal(2, first.ItemsRead);
        Assert.Equal(2, first.ItemsCreated);
        Assert.Equal(0, second.ItemsCreated);
        Assert.Equal(2, second.ItemsSkipped);
        Assert.Equal(1, handler.ClientCredentialRequests);
        Assert.Equal(2, handler.IndexRequests);
        Assert.Equal("static-us", await context.CatalogEntries.Select(entry => entry.Namespace).FirstAsync());
    }

    [Fact]
    public async Task Search_IsLocal_AndResolveCreatesRevisionForChangedDetail()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var now = DateTime.UtcNow;
        var entry = new CatalogEntry
        {
            SourceProvider = "blizzard",
            EntityType = "mount",
            ExternalId = "1",
            Namespace = "static-us",
            Locale = "en_US",
            Name = "Soaring Skyterror",
            SearchText = "soaring skyterror",
            PayloadJson = "{\"name\":\"Old Name\"}",
            PayloadHash = "old-hash",
            CurrentRevisionNumber = 1,
            LicenseOrPolicy = "Blizzard Developer API terms",
            IsAvailable = true,
            FetchedAt = now,
            ValidatedAt = now,
            ExpiresAt = now.AddDays(30),
            CreatedAt = now,
            UpdatedAt = now,
        };
        context.CatalogEntries.Add(entry);
        await context.SaveChangesAsync();
        var handler = new GameDataHandler();
        var service = CreateService(context, CreateClient(handler));

        var local = await service.SearchAsync("Soaring Skyterror", "mount", "en_US", 20);
        var resolved = await service.ResolveDetailAsync(entry.Id);

        Assert.Single(local.Items);
        Assert.True(local.FromLocalDatabase);
        Assert.Equal("Soaring Skyterror", local.Items[0].Name);
        Assert.Equal("Soaring Skyterror", resolved?.Name);
        Assert.Contains("wowhead.com/mount=1/soaring-skyterror", resolved?.WowheadUrl);
        Assert.NotNull(resolved?.LocalImageUrl);
        Assert.NotNull(await service.GetImageAsync(entry.Id));
        Assert.Equal(2, resolved?.RevisionNumber);
        Assert.Contains("/name", await context.CatalogEntryRevisions.Select(revision => revision.ChangedPathsJson).SingleAsync());
    }

    [Fact]
    public async Task ClientRejectsInvalidEntityAndOversizedResponseWithoutLeakingToken()
    {
        var handler = new GameDataHandler { ReturnOversizedResponse = true };
        var client = CreateClient(handler, maxResponseBytes: 32);

        var invalid = await client.GetIndexPageAsync("unknown", "en_US", 1, 100);
        var oversized = await client.GetIndexPageAsync("mount", "en_US", 1, 100);

        Assert.Null(invalid);
        Assert.Null(oversized);
        Assert.Equal(1, handler.ClientCredentialRequests);
        Assert.Equal("game-data-access-token", handler.LastAuthorizationHeader);
    }

    private static CatalogService CreateService(AppDbContext context, IBlizzardGameDataClient client)
    {
        var root = Path.Combine(Path.GetTempPath(), $"warcraftarchive-catalog-test-{Guid.NewGuid():N}");
        var storage = new FileSystemMediaStorage(Options.Create(new MediaStorageSettings { RootPath = root }));
        return new CatalogService(
            context,
            client,
            Options.Create(new GameDataSettings
            {
                Region = "us",
                PrimaryLocale = "en_US",
                FallbackLocale = "es_MX",
                PageSize = 1,
                MaxPagesPerSync = 10,
                RetentionDays = 30,
            }),
            TimeProvider.System,
            storage);
    }

    private static BlizzardGameDataClient CreateClient(GameDataHandler handler, int maxResponseBytes = 1024 * 1024)
    {
        var settings = new BattleNetSettings
        {
            ClientId = "public-client",
            ClientSecret = "server-only-secret",
        };
        return new BlizzardGameDataClient(
            new TestHttpClientFactory(handler),
            Options.Create(settings),
            Options.Create(new GameDataSettings
            {
                Region = "us",
                PrimaryLocale = "en_US",
                FallbackLocale = "es_MX",
                MaxResponseBytes = maxResponseBytes,
            }),
            TimeProvider.System);
    }

    private static async Task<SqliteConnection> OpenConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<AppDbContext> CreateContextAsync(SqliteConnection connection)
    {
        var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private sealed class TestHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class GameDataHandler : HttpMessageHandler
    {
        public int ClientCredentialRequests { get; private set; }
        public int IndexRequests { get; private set; }
        public bool ReturnOversizedResponse { get; init; }
        public string? LastAuthorizationHeader { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath == "/token")
            {
                ClientCredentialRequests++;
                Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
                return Task.FromResult(Json("{\"access_token\":\"game-data-access-token\",\"expires_in\":3600}"));
            }

            LastAuthorizationHeader = request.Headers.Authorization?.Parameter;
            if (ReturnOversizedResponse)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('x', 100), Encoding.UTF8, "application/json") });
            if (request.RequestUri?.AbsolutePath == "/data/wow/media/creature-display/1")
                return Task.FromResult(Json("{\"assets\":[{\"key\":\"avatar\",\"value\":\"https://render.worldofwarcraft.com/us/icons/56/fixture.jpg\"}]}"));
            if (request.RequestUri?.Host == "render.worldofwarcraft.com")
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([0xff, 0xd8, 0xff, 0xd9]),
                };
                response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                return Task.FromResult(response);
            }
            if (request.RequestUri?.AbsolutePath == "/data/wow/mount/1")
                return Task.FromResult(Json("{\"id\":1,\"name\":\"Soaring Skyterror\",\"description\":\"Official detail fixture\",\"creature_displays\":[{\"id\":1,\"key\":{\"href\":\"https://us.api.blizzard.com/data/wow/media/creature-display/1\"}}]}"));
            if (request.RequestUri?.AbsolutePath == "/data/wow/mount/2")
                return Task.FromResult(Json("{\"id\":2,\"name\":\"Dawn Runner\",\"description\":\"Official detail fixture\",\"icon_url\":\"https://render.worldofwarcraft.com/us/icons/56/fixture.jpg\"}"));
            if (request.RequestUri?.Host == "render.worldofwarcraft.com")
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([0xff, 0xd8, 0xff, 0xd9]),
                };
                response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                return Task.FromResult(response);
            }
            IndexRequests++;
            return Task.FromResult(Json("{\"mounts\":[{\"id\":1,\"name\":\"Soaring Skyterror\",\"key\":{\"href\":\"https://us.api.blizzard.com/data/wow/mount/1\"}},{\"id\":2,\"name\":\"Dawn Runner\",\"key\":{\"href\":\"https://us.api.blizzard.com/data/wow/mount/2\"}}]}"));
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
    }
}
