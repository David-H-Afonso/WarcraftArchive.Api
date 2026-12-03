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

public sealed class CharacterServiceTests
{
    [Fact]
    public async Task MergeMovesProgressToChosenDestinationAndRemovesOnlySource()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var owner = new User { Email = "merge@example.test", UserName = "Merge", PasswordHash = "hash", IsActive = true };
        var source = new Character { OwnerUserId = owner.Id, Name = "Mushkan", Class = "Demon Hunter" };
        var target = new Character { OwnerUserId = owner.Id, Name = "Mushkan", Class = "Demon Hunter" };
        var content = new Content { OwnerUserId = owner.Id, Name = "Aberrus", Expansion = "Dragonflight", AllowedDifficulties = (int)DifficultyFlags.Normal };
        context.AddRange(owner, source, target, content);
        context.Trackings.Add(new Tracking { CharacterId = source.Id, Content = content, Difficulty = DifficultyFlags.Normal, Frequency = Frequency.Weekly, Status = TrackingStatus.InProgress });
        await context.SaveChangesAsync();

        var result = await new CharacterService(context).MergeAsync(owner.Id, new MergeCharactersRequest(source.Id, target.Id));

        Assert.NotNull(result);
        Assert.Equal(target.Id, result!.KeptCharacterId);
        Assert.Null(await context.Characters.FirstOrDefaultAsync(character => character.Id == source.Id));
        Assert.Single(await context.Trackings.Where(tracking => tracking.CharacterId == target.Id).ToListAsync());
    }

    [Fact]
    public async Task MergeRejectsConflictingTrackingWithoutChangingEitherCharacter()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var owner = new User { Email = "merge-conflict@example.test", UserName = "Merge Conflict", PasswordHash = "hash", IsActive = true };
        var source = new Character { OwnerUserId = owner.Id, Name = "Source", Class = "Mage" };
        var target = new Character { OwnerUserId = owner.Id, Name = "Target", Class = "Mage" };
        var content = new Content { OwnerUserId = owner.Id, Name = "Raid", Expansion = "Test", AllowedDifficulties = (int)DifficultyFlags.Normal };
        context.AddRange(owner, source, target, content);
        context.Trackings.AddRange(
            new Tracking { CharacterId = source.Id, Content = content, Difficulty = DifficultyFlags.Normal, Frequency = Frequency.Weekly },
            new Tracking { CharacterId = target.Id, Content = content, Difficulty = DifficultyFlags.Normal, Frequency = Frequency.Weekly });
        await context.SaveChangesAsync();

        var result = await new CharacterService(context).MergeAsync(owner.Id, new MergeCharactersRequest(source.Id, target.Id));

        Assert.Null(result);
        Assert.Equal(2, await context.Characters.CountAsync());
        Assert.Equal(2, await context.Trackings.CountAsync());
    }
}
