using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Catalog;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class MountServiceTests
{
    [Fact]
    public async Task SourcesCombineIndependentChance_WhileAttemptsDoNotGrantOwnership()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser();
        var character = new Character { OwnerUserId = user.Id, Name = "Illidan farmer", Class = "Druid", Level = 80 };
        context.AddRange(user, character);
        await context.SaveChangesAsync();
        var service = new MountService(context, TimeProvider.System);
        var mount = await service.CreateAsync(user.Id, new CreateMountRequest("mount-1", "Test mount"));
        await service.AddSourceAsync(user.Id, mount!.Id, new CreateMountSourceRequest("boss", "Weekly boss", DropRate: 0.1, DropRateType: "community_estimate", CharacterId: character.Id, ResetFrequency: "weekly"));
        var second = await service.AddSourceAsync(user.Id, mount.Id, new CreateMountSourceRequest("rare", "Rare spawn", DropRate: 0.2, DropRateType: "official"));

        await service.AddAttemptAsync(user.Id, second!.Id, new MountAttemptRequest(character.Id));
        var result = await service.GetAsync(user.Id, mount.Id);

        Assert.False(result!.IsOwned);
        Assert.InRange(result.CumulativeChance!.Value, 0.279, 0.281);
        Assert.Equal(1, result.Sources.Single(source => source.Id == second.Id).AttemptCount);
    }

    [Fact]
    public async Task ForeignCharacterCannotBeUsedForSourceOrAttempt()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var owner = CreateUser();
        var other = CreateUser();
        var foreignCharacter = new Character { OwnerUserId = other.Id, Name = "Foreign", Class = "Mage", Level = 80 };
        context.AddRange(owner, other, foreignCharacter);
        await context.SaveChangesAsync();
        var service = new MountService(context, TimeProvider.System);
        var mount = await service.CreateAsync(owner.Id, new CreateMountRequest("mount-2", "Owner mount"));

        Assert.Null(await service.AddSourceAsync(owner.Id, mount!.Id, new CreateMountSourceRequest("boss", "Foreign source", CharacterId: foreignCharacter.Id)));
    }

    [Fact]
    public async Task CatalogMountCanBeFollowedIdempotentlyByOwner()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var owner = CreateUser();
        var catalog = new CatalogEntry
        {
            SourceProvider = "blizzard",
            EntityType = "mount",
            ExternalId = "123",
            Namespace = "static-us",
            Locale = "es_ES",
            Name = "Search result mount",
            SearchText = "search result mount",
            PayloadJson = "{}",
            PayloadHash = "hash",
            LicenseOrPolicy = "fixture",
            IsAvailable = true,
            FetchedAt = DateTime.UtcNow,
            ValidatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(30),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        context.AddRange(owner, catalog);
        await context.SaveChangesAsync();
        var service = new MountService(context, TimeProvider.System);

        var first = await service.FollowCatalogMountAsync(owner.Id, new FollowCatalogMountRequest(catalog.Id));
        var second = await service.FollowCatalogMountAsync(owner.Id, new FollowCatalogMountRequest(catalog.Id));

        Assert.True(first!.IsFollowed);
        Assert.True(second!.IsFollowed);
        Assert.False(second.IsOwned);
        Assert.Single(await context.Mounts.ToListAsync());
        Assert.Single(await context.MountOwnerships.ToListAsync());
    }

    [Fact]
    public async Task OwnedCollectionMountIsOwnedWhenFollowed()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var owner = CreateUser();
        var catalog = new CatalogEntry
        {
            SourceProvider = "blizzard",
            EntityType = "mount",
            ExternalId = "363",
            Namespace = "static-us",
            Locale = "en_US",
            Name = "Invincible",
            Description = "Official mount detail",
            SearchText = "invincible",
            PayloadJson = "{\"source\":{\"type\":\"DROP\",\"name\":\"The Lich King\"}}",
            PayloadHash = "hash",
            LicenseOrPolicy = "Blizzard Developer API terms",
            IsAvailable = true,
            FetchedAt = DateTime.UtcNow,
            ValidatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(30),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        context.AddRange(owner, catalog);
        await context.SaveChangesAsync();
        var service = new MountService(context, TimeProvider.System);
        await service.ApplyCollectionAsync(owner.Id, new HashSet<string> { "363" });

        var followed = await service.FollowCatalogMountAsync(owner.Id, new FollowCatalogMountRequest(catalog.Id));

        Assert.True(followed!.IsOwned);
        Assert.Equal("The Lich King", followed.Sources.Single().Name);
        Assert.Equal("boss", followed.Sources.Single().Type);
        Assert.Empty(await context.Trackings.ToListAsync());
    }

    [Fact]
    public async Task RefreshFollowedCatalogMountWithoutExistingSourceCreatesOneSource()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var owner = CreateUser();
        var catalog = new CatalogEntry
        {
            SourceProvider = "blizzard",
            EntityType = "mount",
            ExternalId = "772",
            Namespace = "static-us",
            Locale = "en_US",
            Name = "Soaring Skyterror",
            Description = "Updated mount details",
            SearchText = "soaring skyterror",
            PayloadJson = "{\"source\":{\"type\":\"ACHIEVEMENT\",\"name\":\"Achievement\"}}",
            PayloadHash = "hash",
            LicenseOrPolicy = "Blizzard Developer API terms",
            IsAvailable = true,
            FetchedAt = DateTime.UtcNow,
            ValidatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(30),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        context.AddRange(owner, catalog);
        await context.SaveChangesAsync();
        var mount = new WarcraftArchive.Api.Domain.Entities.Mounts.Mount
        {
            CatalogEntryId = catalog.Id,
            ExternalId = "catalog:blizzard:772",
            Name = catalog.Name,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        context.Mounts.Add(mount);
        context.MountOwnerships.Add(new WarcraftArchive.Api.Domain.Entities.Mounts.MountOwnership
        {
            Mount = mount,
            OwnerUserId = owner.Id,
            Source = "follow",
            ExpiresAt = DateTime.MaxValue,
        });
        await context.SaveChangesAsync();

        var service = new MountService(context, TimeProvider.System, new RefreshCatalogStub(catalog));
        var result = await service.RefreshFromCatalogAsync(owner.Id, mount.Id);

        Assert.NotNull(result);
        Assert.Single(await context.MountSources.ToListAsync());
        Assert.Equal("achievement", result!.Sources.Single().Type);
        Assert.Empty(await context.Trackings.ToListAsync());
    }

    private static User CreateUser() => new() { Email = $"{Guid.NewGuid():N}@test.local", UserName = "Mount User", PasswordHash = "hash", IsActive = true };

    private sealed class RefreshCatalogStub(CatalogEntry catalog) : ICatalogService
    {
        public Task<CatalogEntryResponse?> ResolveDetailAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<CatalogEntryResponse?>(new(
            catalog.Id, catalog.EntityType, catalog.ExternalId, catalog.Name, null, catalog.Description, null, null, null, null, [], true, false, catalog.FetchedAt, catalog.ExpiresAt, null, catalog.SourceProvider, catalog.Namespace, catalog.Locale, 1));
        public Task<CatalogSearchResponse> SearchAsync(string? query, string? entityType, string? locale, int take, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogEntryResponse?> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogImageDescriptor?> GetImageAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<CatalogSyncResponse> SyncAsync(string entityType, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private static async Task<SqliteConnection> OpenConnectionAsync() { var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync(); return connection; }
    private static async Task<AppDbContext> CreateContextAsync(SqliteConnection connection) { var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options); await context.Database.EnsureCreatedAsync(); return context; }
}
