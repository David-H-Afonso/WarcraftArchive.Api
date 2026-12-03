using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Tests;

public sealed class OwnershipServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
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
    public async Task CharacterGetUpdateDelete_AreScopedToAuthenticatedOwner()
    {
        Guid characterAId;
        Guid characterBId;
        await using (var seedContext = CreateContext())
        {
            var characterA = CreateCharacter("Character A", _userAId);
            var characterB = CreateCharacter("Character B", _userBId);
            seedContext.Characters.AddRange(characterA, characterB);
            await seedContext.SaveChangesAsync();
            characterAId = characterA.Id;
            characterBId = characterB.Id;
        }

        await using (var context = CreateContext())
        {
            var service = new CharacterService(context);
            Assert.Equal([characterAId], (await service.GetAllAsync(_userAId)).Select(c => c.Id));
            Assert.Equal([characterBId], (await service.GetAllAsync(_userBId)).Select(c => c.Id));
            Assert.NotNull(await service.GetByIdAsync(characterAId, _userAId));
            Assert.Null(await service.GetByIdAsync(characterBId, _userAId));
            Assert.NotNull(await service.GetByIdAsync(characterBId, _userBId));
            Assert.Null(await service.GetByIdAsync(characterAId, _userBId));

            var request = new UpdateCharacterRequest("Stolen", 80, "Warlock", null, null, null);
            Assert.Null(await service.UpdateAsync(characterBId, _userAId, request));
            Assert.Null(await service.UpdateAsync(characterAId, _userBId, request));
            Assert.False(await service.DeleteAsync(characterBId, _userAId));
            Assert.False(await service.DeleteAsync(characterAId, _userBId));

            var updated = await service.UpdateAsync(characterAId, _userAId, request);
            Assert.Equal("Stolen", updated?.Name);
            Assert.True(await service.DeleteAsync(characterAId, _userAId));
        }

        await using var verifyContext = CreateContext();
        Assert.False(await verifyContext.Characters.AnyAsync(character => character.Id == characterAId));
        Assert.Equal("Character B", await verifyContext.Characters
            .Where(character => character.Id == characterBId)
            .Select(character => character.Name)
            .SingleAsync());
    }

    [Fact]
    public async Task CharacterCreateAndUpdate_RejectForeignOrMissingWarbandsInBothDirections()
    {
        Guid characterAId;
        Guid characterBId;
        Guid warbandAId;
        Guid warbandBId;
        await using (var seedContext = CreateContext())
        {
            var characterA = CreateCharacter("Character A", _userAId);
            var characterB = CreateCharacter("Character B", _userBId);
            var warbandA = CreateWarband("User A Warband", _userAId);
            var warbandB = CreateWarband("User B Warband", _userBId);
            seedContext.AddRange(characterA, characterB, warbandA, warbandB);
            await seedContext.SaveChangesAsync();
            characterAId = characterA.Id;
            characterBId = characterB.Id;
            warbandAId = warbandA.Id;
            warbandBId = warbandB.Id;
        }

        var missingWarbandId = Guid.NewGuid();
        await using (var context = CreateContext())
        {
            var service = new CharacterService(context);
            Assert.Null(await service.CreateAsync(_userAId, CreateCharacterRequest("A to B", warbandBId)));
            Assert.Null(await service.CreateAsync(_userBId, CreateCharacterRequest("B to A", warbandAId)));
            Assert.Null(await service.CreateAsync(_userAId, CreateCharacterRequest("Missing", missingWarbandId)));
            Assert.Null(await service.CreateAsync(_userBId, CreateCharacterRequest("Missing B", missingWarbandId)));

            Assert.Null(await service.UpdateAsync(
                characterAId, _userAId, UpdateCharacterRequest("Character A", warbandBId)));
            Assert.Null(await service.UpdateAsync(
                characterBId, _userBId, UpdateCharacterRequest("Character B", warbandAId)));
            Assert.Null(await service.UpdateAsync(
                characterAId, _userAId, UpdateCharacterRequest("Character A", missingWarbandId)));
            Assert.Null(await service.UpdateAsync(
                characterBId, _userBId, UpdateCharacterRequest("Character B", missingWarbandId)));

            var spoofedOwnerRequest = CreateCharacterRequest("Owned A", warbandAId) with
            {
                OwnerUserId = _userBId,
            };
            var ownedA = Assert.IsType<CharacterDto>(await service.CreateAsync(_userAId, spoofedOwnerRequest));
            Assert.Equal(_userAId, ownedA.OwnerUserId);
            Assert.NotNull(await service.CreateAsync(
                _userBId, CreateCharacterRequest("Owned B", warbandBId)));
        }

        await using var verifyContext = CreateContext();
        Assert.Equal(4, await verifyContext.Characters.CountAsync());
        Assert.Null(await verifyContext.Characters
            .Where(character => character.Id == characterAId)
            .Select(character => character.WarbandId)
            .SingleAsync());
        Assert.Null(await verifyContext.Characters
            .Where(character => character.Id == characterBId)
            .Select(character => character.WarbandId)
            .SingleAsync());
    }

    [Fact]
    public async Task ContentGet_IsScopedToAuthenticatedOwner()
    {
        Guid contentAId;
        Guid contentBId;
        await using (var seedContext = CreateContext())
        {
            var contentA = CreateContent("Content A", _userAId);
            var contentB = CreateContent("Content B", _userBId);
            seedContext.Contents.AddRange(contentA, contentB);
            await seedContext.SaveChangesAsync();
            contentAId = contentA.Id;
            contentBId = contentB.Id;
        }

        await using var context = CreateContext();
        var service = new ContentService(context);
        Assert.Equal([contentAId], (await service.GetAllAsync(_userAId)).Select(c => c.Id));
        Assert.Equal([contentBId], (await service.GetAllAsync(_userBId)).Select(c => c.Id));
        Assert.NotNull(await service.GetByIdAsync(contentAId, _userAId));
        Assert.Null(await service.GetByIdAsync(contentBId, _userAId));
        Assert.NotNull(await service.GetByIdAsync(contentBId, _userBId));
        Assert.Null(await service.GetByIdAsync(contentAId, _userBId));
    }

    [Fact]
    public async Task ContentCreateAndUpdate_RejectForeignMissingAndMixedMotiveListsInBothDirections()
    {
        Guid contentAId;
        Guid contentBId;
        Guid motiveAId;
        Guid motiveBId;
        await using (var seedContext = CreateContext())
        {
            var motiveA = CreateMotive("Motive A", _userAId);
            var motiveB = CreateMotive("Motive B", _userBId);
            var contentA = CreateContent("Content A", _userAId);
            var contentB = CreateContent("Content B", _userBId);
            contentA.Motives.Add(motiveA);
            contentB.Motives.Add(motiveB);
            seedContext.AddRange(contentA, contentB);
            await seedContext.SaveChangesAsync();
            contentAId = contentA.Id;
            contentBId = contentB.Id;
            motiveAId = motiveA.Id;
            motiveBId = motiveB.Id;
        }

        var missingMotiveId = Guid.NewGuid();
        await using (var context = CreateContext())
        {
            var service = new ContentService(context);
            Assert.Null(await service.CreateAsync(
                _userAId, CreateContentRequest("A Foreign", [motiveBId])));
            Assert.Null(await service.CreateAsync(
                _userBId, CreateContentRequest("B Foreign", [motiveAId])));
            Assert.Null(await service.CreateAsync(
                _userAId, CreateContentRequest("A Mixed", [motiveAId, motiveBId])));
            Assert.Null(await service.CreateAsync(
                _userBId, CreateContentRequest("B Mixed", [motiveBId, motiveAId])));
            Assert.Null(await service.CreateAsync(
                _userAId, CreateContentRequest("Missing", [motiveAId, missingMotiveId])));
            Assert.Null(await service.CreateAsync(
                _userBId, CreateContentRequest("Missing B", [motiveBId, missingMotiveId])));

            Assert.Null(await service.UpdateAsync(
                contentAId, _userAId, UpdateContentRequest("Changed A", [motiveAId, motiveBId])));
            Assert.Null(await service.UpdateAsync(
                contentBId, _userBId, UpdateContentRequest("Changed B", [motiveBId, motiveAId])));
            Assert.Null(await service.UpdateAsync(
                contentAId, _userAId, UpdateContentRequest("Missing A", [motiveAId, missingMotiveId])));
            Assert.Null(await service.UpdateAsync(
                contentBId, _userBId, UpdateContentRequest("Missing B", [motiveBId, missingMotiveId])));

            Assert.NotNull(await service.CreateAsync(
                _userAId, CreateContentRequest("Owned A", [motiveAId, motiveAId])));
            Assert.NotNull(await service.CreateAsync(
                _userBId, CreateContentRequest("Owned B", [motiveBId])));
            Assert.NotNull(await service.UpdateAsync(
                contentAId, _userAId, UpdateContentRequest("Valid A", [motiveAId])));
            Assert.NotNull(await service.UpdateAsync(
                contentBId, _userBId, UpdateContentRequest("Valid B", [motiveBId])));
        }

        await using var verifyContext = CreateContext();
        Assert.Equal(4, await verifyContext.Contents.CountAsync());
        var contents = await verifyContext.Contents.Include(content => content.Motives).ToListAsync();
        Assert.All(contents, content => Assert.All(
            content.Motives,
            motive => Assert.Equal(content.OwnerUserId, motive.OwnerUserId)));
    }

    [Fact]
    public async Task ContentUpdateDelete_AreScopedToAuthenticatedOwner()
    {
        var contentA = CreateContent("Content A", _userAId);
        var contentB = CreateContent("Content B", _userBId);
        await using (var seedContext = CreateContext())
        {
            seedContext.AddRange(contentA, contentB);
            await seedContext.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            var service = new ContentService(context);
            Assert.Null(await service.UpdateAsync(
                contentB.Id, _userAId, UpdateContentRequest("Stolen", [])));
            Assert.Null(await service.UpdateAsync(
                contentA.Id, _userBId, UpdateContentRequest("Stolen", [])));
            Assert.False(await service.DeleteAsync(contentB.Id, _userAId));
            Assert.False(await service.DeleteAsync(contentA.Id, _userBId));
            Assert.NotNull(await service.UpdateAsync(
                contentA.Id, _userAId, UpdateContentRequest("Updated A", [])));
            Assert.True(await service.DeleteAsync(contentA.Id, _userAId));
        }

        await using var verifyContext = CreateContext();
        Assert.Null(await verifyContext.Contents.FindAsync(contentA.Id));
        Assert.Equal("Content B", (await verifyContext.Contents.FindAsync(contentB.Id))?.Name);
    }

    [Fact]
    public async Task OwnershipSensitiveExports_DoNotLeakMixedOwnerAssociations()
    {
        var warbandB = CreateWarband("Foreign Warband", _userBId);
        var motiveA = CreateMotive("Owned Motive", _userAId);
        var motiveB = CreateMotive("Foreign Motive", _userBId);
        var characterA = CreateCharacter("Character A", _userAId);
        characterA.Warband = warbandB;
        var contentA = CreateContent("Owned Content", _userAId);
        contentA.Motives.Add(motiveA);
        contentA.Motives.Add(motiveB);
        var contentB = CreateContent("Foreign Content", _userBId);
        await using (var seedContext = CreateContext())
        {
            seedContext.AddRange(
                CreateTracking(characterA, contentA),
                CreateTracking(characterA, contentB, DifficultyFlags.Heroic));
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateContext();
        var character = Assert.Single(await new CharacterService(context).GetAllAsync(_userAId));
        Assert.Null(character.WarbandId);
        Assert.Null(character.WarbandName);
        var content = Assert.Single(await new ContentService(context).GetAllAsync(_userAId));
        Assert.Equal([motiveA.Id], content.Motives.Select(motive => motive.Id));

        var service = new DataService(context);
        var characters = await service.ExportCharactersAsync(_userAId);
        var contents = await service.ExportContentAsync(_userAId);
        var progress = await service.ExportProgressAsync(_userAId);

        Assert.Contains("Character A", characters);
        Assert.DoesNotContain("Foreign Warband", characters);
        Assert.Contains("Owned Motive", contents);
        Assert.DoesNotContain("Foreign Motive", contents);
        Assert.Contains("Owned Content", progress);
        Assert.DoesNotContain("Foreign Content", progress);
    }

    [Fact]
    public async Task WarbandCrudAndReorder_AreScopedInBothDirections()
    {
        var warbandA = CreateWarband("Warband A", _userAId);
        var warbandB = CreateWarband("Warband B", _userBId);
        await using (var seedContext = CreateContext())
        {
            seedContext.AddRange(warbandA, warbandB);
            await seedContext.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            var service = new WarbandService(context);
            Assert.Equal([warbandA.Id], (await service.GetAllAsync(_userAId)).Select(w => w.Id));
            Assert.Equal([warbandB.Id], (await service.GetAllAsync(_userBId)).Select(w => w.Id));
            Assert.NotNull(await service.GetByIdAsync(warbandA.Id, _userAId));
            Assert.Null(await service.GetByIdAsync(warbandB.Id, _userAId));
            Assert.NotNull(await service.GetByIdAsync(warbandB.Id, _userBId));
            Assert.Null(await service.GetByIdAsync(warbandA.Id, _userBId));

            Assert.Null(await service.UpdateAsync(
                warbandB.Id, _userAId, new UpdateWarbandRequest("Stolen B", null)));
            Assert.Null(await service.UpdateAsync(
                warbandA.Id, _userBId, new UpdateWarbandRequest("Stolen A", null)));
            Assert.False(await service.DeleteAsync(warbandB.Id, _userAId));
            Assert.False(await service.DeleteAsync(warbandA.Id, _userBId));
            Assert.False(await service.ReorderAsync(_userAId,
                [new(warbandA.Id, 10), new(warbandB.Id, 11)]));
            Assert.False(await service.ReorderAsync(_userBId,
                [new(warbandB.Id, 10), new(warbandA.Id, 11)]));

            Assert.NotNull((await service.CreateAsync(
                _userAId, new CreateWarbandRequest("Created A", null))).Dto);
            Assert.NotNull((await service.CreateAsync(
                _userBId, new CreateWarbandRequest("Created B", null))).Dto);
            Assert.NotNull(await service.UpdateAsync(
                warbandA.Id, _userAId, new UpdateWarbandRequest("Updated A", null)));
            Assert.True(await service.DeleteAsync(warbandA.Id, _userAId));
        }

        await using var verifyContext = CreateContext();
        Assert.Null(await verifyContext.Warbands.FindAsync(warbandA.Id));
        Assert.Equal("Warband B", (await verifyContext.Warbands.FindAsync(warbandB.Id))?.Name);
        Assert.Equal(0, (await verifyContext.Warbands.FindAsync(warbandB.Id))?.SortOrder);
    }

    [Fact]
    public async Task UserMotiveCrud_IsScopedInBothDirections()
    {
        var motiveA = CreateMotive("Motive A", _userAId);
        var motiveB = CreateMotive("Motive B", _userBId);
        await using (var seedContext = CreateContext())
        {
            seedContext.AddRange(motiveA, motiveB);
            await seedContext.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            var service = new UserMotiveService(context);
            Assert.Equal([motiveA.Id], (await service.GetAllAsync(_userAId)).Select(m => m.Id));
            Assert.Equal([motiveB.Id], (await service.GetAllAsync(_userBId)).Select(m => m.Id));
            Assert.NotNull(await service.GetByIdAsync(motiveA.Id, _userAId));
            Assert.Null(await service.GetByIdAsync(motiveB.Id, _userAId));
            Assert.NotNull(await service.GetByIdAsync(motiveB.Id, _userBId));
            Assert.Null(await service.GetByIdAsync(motiveA.Id, _userBId));

            Assert.Null(await service.UpdateAsync(
                motiveB.Id, _userAId, new UpdateUserMotiveRequest("Stolen B", null)));
            Assert.Null(await service.UpdateAsync(
                motiveA.Id, _userBId, new UpdateUserMotiveRequest("Stolen A", null)));
            Assert.False(await service.DeleteAsync(motiveB.Id, _userAId));
            Assert.False(await service.DeleteAsync(motiveA.Id, _userBId));

            Assert.NotNull((await service.CreateAsync(
                _userAId, new CreateUserMotiveRequest("Created A", null))).Dto);
            Assert.NotNull((await service.CreateAsync(
                _userBId, new CreateUserMotiveRequest("Created B", null))).Dto);
            Assert.NotNull(await service.UpdateAsync(
                motiveA.Id, _userAId, new UpdateUserMotiveRequest("Updated A", null)));
            Assert.True(await service.DeleteAsync(motiveA.Id, _userAId));
        }

        await using var verifyContext = CreateContext();
        Assert.Null(await verifyContext.UserMotives.FindAsync(motiveA.Id));
        Assert.Equal("Motive B", (await verifyContext.UserMotives.FindAsync(motiveB.Id))?.Name);
    }

    [Fact]
    public async Task TrackingGetUpdateDelete_RequireOwnershipOfCharacterAndContent()
    {
        Guid ownTrackingId;
        Guid userBTrackingId;
        Guid characterOwnedMixedId;
        Guid contentOwnedMixedId;
        await using (var seedContext = CreateContext())
        {
            var characterA = CreateCharacter("Character A", _userAId);
            var characterB = CreateCharacter("Character B", _userBId);
            var contentA = CreateContent("Content A", _userAId);
            var contentB = CreateContent("Content B", _userBId);
            var ownTracking = CreateTracking(characterA, contentA);
            var userBTracking = CreateTracking(characterB, contentB);
            var characterOwnedMixed = CreateTracking(characterA, contentB, DifficultyFlags.Heroic);
            var contentOwnedMixed = CreateTracking(characterB, contentA, DifficultyFlags.Mythic);
            seedContext.Trackings.AddRange(ownTracking, userBTracking, characterOwnedMixed, contentOwnedMixed);
            await seedContext.SaveChangesAsync();
            ownTrackingId = ownTracking.Id;
            userBTrackingId = userBTracking.Id;
            characterOwnedMixedId = characterOwnedMixed.Id;
            contentOwnedMixedId = contentOwnedMixed.Id;
        }

        var update = new UpdateTrackingRequest(
            DifficultyFlags.Normal,
            Frequency.Weekly,
            TrackingStatus.InProgress,
            "Changed",
            null);
        await using (var context = CreateContext())
        {
            var service = new TrackingService(context);
            Assert.Equal([ownTrackingId], (await service.GetAllAsync(
                _userAId, null, null, null, null, null, null)).Select(t => t.Id));
            Assert.Equal([userBTrackingId], (await service.GetAllAsync(
                _userBId, null, null, null, null, null, null)).Select(t => t.Id));
            Assert.NotNull(await service.GetByIdAsync(ownTrackingId, _userAId));
            Assert.Null(await service.GetByIdAsync(userBTrackingId, _userAId));
            Assert.Null(await service.GetByIdAsync(characterOwnedMixedId, _userAId));
            Assert.Null(await service.GetByIdAsync(contentOwnedMixedId, _userAId));
            Assert.NotNull(await service.GetByIdAsync(userBTrackingId, _userBId));
            Assert.Null(await service.GetByIdAsync(ownTrackingId, _userBId));
            Assert.Null(await service.GetByIdAsync(characterOwnedMixedId, _userBId));
            Assert.Null(await service.GetByIdAsync(contentOwnedMixedId, _userBId));

            Assert.Null((await service.UpdateAsync(userBTrackingId, _userAId, update)).Dto);
            Assert.Null((await service.UpdateAsync(characterOwnedMixedId, _userAId, update)).Dto);
            Assert.Null((await service.UpdateAsync(contentOwnedMixedId, _userAId, update)).Dto);
            Assert.False(await service.DeleteAsync(userBTrackingId, _userAId));
            Assert.False(await service.DeleteAsync(characterOwnedMixedId, _userAId));
            Assert.False(await service.DeleteAsync(contentOwnedMixedId, _userAId));
            Assert.Null((await service.UpdateAsync(ownTrackingId, _userBId, update)).Dto);
            Assert.False(await service.DeleteAsync(ownTrackingId, _userBId));

            Assert.NotNull((await service.UpdateAsync(ownTrackingId, _userAId, update)).Dto);
            Assert.True(await service.DeleteAsync(ownTrackingId, _userAId));
        }

        await using var verifyContext = CreateContext();
        var protectedTrackings = await verifyContext.Trackings
            .Where(tracking => tracking.Id == userBTrackingId
                || tracking.Id == characterOwnedMixedId
                || tracking.Id == contentOwnedMixedId)
            .ToListAsync();
        Assert.Equal(3, protectedTrackings.Count);
        Assert.All(protectedTrackings, tracking =>
        {
            Assert.Equal(TrackingStatus.NotStarted, tracking.Status);
            Assert.Null(tracking.Comment);
        });
    }

    [Fact]
    public async Task TrackingCreate_RejectsForeignAssociationsInBothDirections()
    {
        var characterA = CreateCharacter("Character A", _userAId);
        var characterB = CreateCharacter("Character B", _userBId);
        var contentA = CreateContent("Content A", _userAId);
        var contentB = CreateContent("Content B", _userBId);
        await using (var seedContext = CreateContext())
        {
            seedContext.AddRange(characterA, characterB, contentA, contentB);
            await seedContext.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            var service = new TrackingService(context);
            Assert.Equal("Content not found.", (await service.CreateAsync(
                _userAId, CreateTrackingRequest(characterA.Id, contentB.Id))).Error);
            Assert.Equal("Character not found.", (await service.CreateAsync(
                _userAId, CreateTrackingRequest(characterB.Id, contentA.Id))).Error);
            Assert.Equal("Content not found.", (await service.CreateAsync(
                _userBId, CreateTrackingRequest(characterB.Id, contentA.Id))).Error);
            Assert.Equal("Character not found.", (await service.CreateAsync(
                _userBId, CreateTrackingRequest(characterA.Id, contentB.Id))).Error);

            Assert.NotNull((await service.CreateAsync(
                _userAId, CreateTrackingRequest(characterA.Id, contentA.Id))).Dto);
            Assert.NotNull((await service.CreateAsync(
                _userBId, CreateTrackingRequest(characterB.Id, contentB.Id))).Dto);
        }

        await using var verifyContext = CreateContext();
        var trackings = await verifyContext.Trackings
            .Include(tracking => tracking.Character)
            .Include(tracking => tracking.Content)
            .ToListAsync();
        Assert.Equal(2, trackings.Count);
        Assert.All(trackings, tracking =>
            Assert.Equal(tracking.Character.OwnerUserId, tracking.Content.OwnerUserId));
    }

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

    private static Character CreateCharacter(string name, Guid ownerId) => new()
    {
        Name = name,
        Class = "Mage",
        OwnerUserId = ownerId,
    };

    private static CreateCharacterRequest CreateCharacterRequest(string name, Guid? warbandId) =>
        new(name, 80, "Mage", null, null, warbandId, null);

    private static UpdateCharacterRequest UpdateCharacterRequest(string name, Guid? warbandId) =>
        new(name, 80, "Mage", null, null, warbandId);

    private static Warband CreateWarband(string name, Guid ownerId) => new()
    {
        Name = name,
        OwnerUserId = ownerId,
    };

    private static UserMotive CreateMotive(string name, Guid ownerId) => new()
    {
        Name = name,
        OwnerUserId = ownerId,
    };

    private static Content CreateContent(string name, Guid ownerId) => new()
    {
        Name = name,
        Expansion = "Test Expansion",
        OwnerUserId = ownerId,
        AllowedDifficulties = (int)(DifficultyFlags.Normal | DifficultyFlags.Heroic | DifficultyFlags.Mythic),
    };

    private static CreateContentRequest CreateContentRequest(string name, List<Guid> motiveIds) =>
        new(name, "Test Expansion", null, (int)DifficultyFlags.Normal, motiveIds);

    private static UpdateContentRequest UpdateContentRequest(string name, List<Guid> motiveIds) =>
        new(name, "Test Expansion", null, (int)DifficultyFlags.Normal, motiveIds);

    private static CreateTrackingRequest CreateTrackingRequest(Guid characterId, Guid contentId) =>
        new(characterId, contentId, DifficultyFlags.Normal, Frequency.Weekly);

    private static Tracking CreateTracking(
        Character character,
        Content content,
        DifficultyFlags difficulty = DifficultyFlags.Normal) => new()
    {
        Character = character,
        Content = content,
        Difficulty = difficulty,
        Frequency = Frequency.Weekly,
        Status = TrackingStatus.NotStarted,
    };
}
