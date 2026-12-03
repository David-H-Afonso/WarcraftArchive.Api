using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class HubServiceTests
{
    [Fact]
    public async Task HubsAreCharacterScoped_AndUsefulTimersBecomeActions()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser();
        var character = new Character { OwnerUserId = user.Id, Name = "Illidan farmer", Class = "Druid", Level = 80 };
        context.AddRange(user, character);
        await context.SaveChangesAsync();
        var service = new HubService(context, TimeProvider.System);
        var hub = await service.CreateAsync(user.Id, new CreateHubRequest(character.Id, "garrison", 3, 100));
        Assert.NotNull(hub);
        await service.AddMissionAsync(user.Id, hub!.Id, new CreateHubMissionRequest("mission-1", "Ready mission", "complete", CompletesAt: DateTime.UtcNow.AddMinutes(-1)));
        await service.AddWorkOrderAsync(user.Id, hub.Id, new CreateWorkOrderRequest("Stables", "ready", 2, DateTime.UtcNow.AddMinutes(-1)));

        var result = (await service.GetAllAsync(user.Id)).Single();

        Assert.Equal(character.Id, result.CharacterId);
        Assert.Contains("Collect Ready mission", result.UsefulActions);
        Assert.Contains("Collect Stables", result.UsefulActions);
    }

    [Fact]
    public async Task EvokerCannotHaveLegionClassHall()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser();
        var evoker = new Character { OwnerUserId = user.Id, Name = "Evoker", Class = "Evoker", Level = 70 };
        context.AddRange(user, evoker);
        await context.SaveChangesAsync();

        var result = await new HubService(context, TimeProvider.System).CreateAsync(user.Id, new CreateHubRequest(evoker.Id, "class_hall"));

        Assert.Null(result);
    }

    [Fact]
    public async Task ForeignCharacterCannotCreateHub()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var owner = CreateUser();
        var other = CreateUser();
        var foreign = new Character { OwnerUserId = other.Id, Name = "Foreign", Class = "Mage", Level = 80 };
        context.AddRange(owner, other, foreign);
        await context.SaveChangesAsync();

        var result = await new HubService(context, TimeProvider.System).CreateAsync(owner.Id, new CreateHubRequest(foreign.Id, "garrison"));

        Assert.Null(result);
    }

    private static User CreateUser() => new() { Email = $"{Guid.NewGuid():N}@test.local", UserName = "Hub User", PasswordHash = "hash", IsActive = true };
    private static async Task<SqliteConnection> OpenConnectionAsync() { var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync(); return connection; }
    private static async Task<AppDbContext> CreateContextAsync(SqliteConnection connection) { var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options); await context.Database.EnsureCreatedAsync(); return context; }
}
