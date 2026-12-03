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

public sealed class ResetLogicTests
{
    [Theory]
    [InlineData("2026-08-30T14:59:59Z", "2026-08-30T15:00:00Z")]
    [InlineData("2026-08-30T15:00:00Z", "2026-08-31T15:00:00Z")]
    public void DailyResetUsesFixedNorthAmericaUtcBoundary(string now, string expected)
    {
        Assert.Equal(DateTime.Parse(expected).ToUniversalTime(), WowResetSchedule.GetNextResetUtc("daily", DateTime.Parse(now).ToUniversalTime()));
    }

    [Theory]
    [InlineData("2026-09-01T14:59:59Z", "2026-09-01T15:00:00Z")]
    [InlineData("2026-09-01T15:00:00Z", "2026-09-08T15:00:00Z")]
    public void WeeklyResetUsesTuesdayUtcBoundary(string now, string expected)
    {
        Assert.Equal(DateTime.Parse(expected).ToUniversalTime(), WowResetSchedule.GetNextResetUtc("weekly", DateTime.Parse(now).ToUniversalTime()));
    }

    [Fact]
    public void TrackingTransitionsFromFinishedToPreviousPeriodThenNotStarted()
    {
        var tracking = new Tracking
        {
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.Finished,
            LastCompletedAt = new DateTime(2026, 8, 31, 12, 0, 0, DateTimeKind.Utc),
        };

        Assert.True(TrackingResetTransitions.Apply(tracking, new DateTime(2026, 9, 1, 15, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TrackingStatus.LastWeek, tracking.Status);
        Assert.True(TrackingResetTransitions.Apply(tracking, new DateTime(2026, 9, 8, 15, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TrackingStatus.NotStarted, tracking.Status);
    }

    [Fact]
    public void PersistedUnspecifiedTimestampIsInterpretedAsUtc()
    {
        var tracking = new Tracking
        {
            Frequency = Frequency.Daily,
            Status = TrackingStatus.Finished,
            LastCompletedAt = new DateTime(2026, 8, 30, 14, 59, 59, DateTimeKind.Unspecified),
        };

        Assert.True(TrackingResetTransitions.Apply(tracking, new DateTime(2026, 8, 30, 15, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TrackingStatus.LastDay, tracking.Status);
    }

    [Fact]
    public async Task ManualWeeklyResetTransitionsWeeklyAndDailyTrackings()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var owner = new User { Email = "manual-reset@test.local", UserName = "Manual Reset", PasswordHash = "hash", IsActive = true };
        var character = new Character { OwnerUserId = owner.Id, Name = "Resetter", Class = "Mage" };
        var content = new Content { OwnerUserId = owner.Id, Name = "Reset content", Expansion = "Test", AllowedDifficulties = 15 };
        var weekly = new Tracking { Character = character, Content = content, Difficulty = DifficultyFlags.Normal, Frequency = Frequency.Weekly, Status = TrackingStatus.Finished };
        var daily = new Tracking { Character = character, Content = content, Difficulty = DifficultyFlags.Heroic, Frequency = Frequency.Daily, Status = TrackingStatus.InProgress };
        context.AddRange(owner, character, content, weekly, daily);
        await context.SaveChangesAsync();

        var result = await new ResetService(context).ApplyWeeklyResetAsync();

        Assert.Equal((1, 1), result);
        Assert.Equal(TrackingStatus.LastWeek, weekly.Status);
        Assert.Equal(TrackingStatus.NotStarted, daily.Status);
    }

    [Fact]
    public async Task TrackingReadReconcilesMissedResetWithoutBrowserTimer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var owner = new User { Email = "reset@test.local", UserName = "Reset", PasswordHash = "hash", IsActive = true };
        var character = new Character { OwnerUserId = owner.Id, Name = "Timer", Class = "Mage" };
        var content = new Content { OwnerUserId = owner.Id, Name = "Weekly", Expansion = "Test", AllowedDifficulties = 2 };
        var beforeReset = new DateTime(2026, 8, 31, 12, 0, 0, DateTimeKind.Utc);
        var tracking = new Tracking
        {
            Character = character,
            Content = content,
            Difficulty = DifficultyFlags.Normal,
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.InProgress,
        };
        context.AddRange(owner, character, content, tracking);
        await context.SaveChangesAsync();
        // SaveChanges stamps new records with the machine clock. Seed a persisted pre-reset value.
        await context.Trackings.Where(item => item.Id == tracking.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.UpdatedAt, beforeReset));
        context.ChangeTracker.Clear();
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 9, 1, 15, 0, 1, TimeSpan.Zero));

        var result = await new TrackingService(context, time).GetAllAsync(owner.Id, null, null, null, null, null, null);

        Assert.Equal(TrackingStatus.NotStarted, Assert.Single(result).Status);
    }

    [Fact]
    public async Task TodayReadsOpenTrackingsAndActionsUpdateTheTracking()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var owner = new User { Email = "today@test.local", UserName = "Today", PasswordHash = "hash", IsActive = true };
        var character = new Character { OwnerUserId = owner.Id, Name = "Today farmer", Class = "Mage" };
        var content = new Content { OwnerUserId = owner.Id, Name = "Today content", Expansion = "Test", AllowedDifficulties = 2 };
        var tracking = new Tracking
        {
            Character = character,
            Content = content,
            Difficulty = DifficultyFlags.Normal,
            Frequency = Frequency.Daily,
            Status = TrackingStatus.NotStarted,
        };
        context.AddRange(owner, character, content, tracking);
        await context.SaveChangesAsync();
        var service = new TrackingService(context, new ManualTimeProvider(new DateTimeOffset(2026, 8, 31, 12, 0, 0, TimeSpan.Zero)));

        var today = await service.GetTodayAsync(owner.Id);
        Assert.Equal(tracking.Id, Assert.Single(today.Trackings).Id);

        var action = await service.ApplyActionAsync(tracking.Id, owner.Id, new TrackingActionRequest("done", "completed today"));

        Assert.Equal(TrackingStatus.Finished, action.Response!.Status);
        Assert.Empty((await service.GetTodayAsync(owner.Id)).Trackings);
    }

    [Fact]
    public async Task TodayIncludesLastWeekTrackingsAlongsideOtherOpenTrackings()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var owner = new User { Email = "last-week-today@test.local", UserName = "Last Week Today", PasswordHash = "hash", IsActive = true };
        var character = new Character { OwnerUserId = owner.Id, Name = "Priority farmer", Class = "Mage" };
        var urgentContent = new Content { OwnerUserId = owner.Id, Name = "Last week content", Expansion = "Test", AllowedDifficulties = 2 };
        var pendingContent = new Content { OwnerUserId = owner.Id, Name = "Pending content", Expansion = "Test", AllowedDifficulties = 2 };
        var lastWeek = new Tracking
        {
            Character = character,
            Content = urgentContent,
            Difficulty = DifficultyFlags.Normal,
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.LastWeek,
        };
        var pending = new Tracking
        {
            Character = character,
            Content = pendingContent,
            Difficulty = DifficultyFlags.Normal,
            Frequency = Frequency.Weekly,
            Status = TrackingStatus.Pending,
        };
        context.AddRange(owner, character, urgentContent, pendingContent, lastWeek, pending);
        await context.SaveChangesAsync();
        var service = new TrackingService(context, new ManualTimeProvider(new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero)));

        var today = await service.GetTodayAsync(owner.Id);

        Assert.Equal(new[] { pending.Id, lastWeek.Id }, today.Trackings.Select(tracking => tracking.Id));
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
