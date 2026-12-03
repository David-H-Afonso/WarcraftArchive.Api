using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class ReputationServiceTests
{
    [Theory]
    [InlineData("classic", "character")]
    [InlineData("renown", "character_group")]
    [InlineData("paragon", "character_group")]
    public async Task ProgressSummaryPreservesTypeAndScope(string progressType, string scopeType)
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser();
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var service = new ReputationService(context, TimeProvider.System);
        var faction = await service.CreateFactionAsync(user.Id, new CreateFactionRequest("faction-1", "Test Faction"));

        var track = await service.CreateTrackAsync(user.Id, new CreateReputationTrackRequest(
            faction!.Id, "Test Track", progressType, scopeType, CurrentPoints: 2500, TargetPoints: 10000, CurrentLevel: 2, TargetLevel: 5));

        Assert.Equal(progressType, track?.ProgressType);
        Assert.Equal(scopeType, track?.ScopeType);
        Assert.Equal(7500, track?.PointsRemaining);
        Assert.Equal(0.25, track?.ProgressRatio);
        Assert.Equal("Reach level 3", track?.NextAction);
    }

    [Fact]
    public async Task CharacterScopedTrackRejectsForeignCharacter()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var owner = CreateUser();
        var other = CreateUser();
        var foreignCharacter = new Character { OwnerUserId = other.Id, Name = "Foreign", Class = "Mage", Level = 80 };
        context.AddRange(owner, other, foreignCharacter);
        await context.SaveChangesAsync();
        var service = new ReputationService(context, TimeProvider.System);
        var faction = await service.CreateFactionAsync(owner.Id, new CreateFactionRequest("faction-2", "Owner Faction"));

        var result = await service.CreateTrackAsync(owner.Id, new CreateReputationTrackRequest(
            faction!.Id, "Invalid Track", ScopeType: "character", CharacterId: foreignCharacter.Id));

        Assert.Null(result);
    }

    private static User CreateUser() => new() { Email = $"{Guid.NewGuid():N}@test.local", UserName = "Rep User", PasswordHash = "hash", IsActive = true };
    private static async Task<SqliteConnection> OpenConnectionAsync() { var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync(); return connection; }
    private static async Task<AppDbContext> CreateContextAsync(SqliteConnection connection) { var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options); await context.Database.EnsureCreatedAsync(); return context; }
}
