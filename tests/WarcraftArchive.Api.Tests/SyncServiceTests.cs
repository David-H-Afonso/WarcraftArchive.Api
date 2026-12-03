using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Sync;
using WarcraftArchive.Api.Infrastructure.ExternalServices;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class SyncServiceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 8, 26, 12, 0, 0, TimeSpan.Zero));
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
    public async Task Success_IsIdempotent_AndChangedPayloadUpdatesInPlace()
    {
        Guid[] firstIds;
        await using (var context = CreateContext())
        {
            var first = await CreateService(context).StartAsync(_userAId, new StartSyncRequest());
            Assert.Equal(SyncRunStatuses.Succeeded, first.Run?.Status);
            Assert.Equal(2, first.Run?.ItemsCreated);
            Assert.Equal(2, first.Run?.ItemsRead);
            firstIds = await context.SourceRecords.OrderBy(record => record.SourceEntityId)
                .Select(record => record.Id).ToArrayAsync();
            Assert.Equal(2, firstIds.Length);
            Assert.Single(await context.SyncCursors.ToListAsync());
        }

        await using (var context = CreateContext())
        {
            var repeated = await CreateService(context).StartAsync(_userAId, new StartSyncRequest());
            Assert.Equal(0, repeated.Run?.ItemsCreated);
            Assert.Equal(0, repeated.Run?.ItemsUpdated);
            Assert.Equal(2, repeated.Run?.ItemsSkipped);
        }

        await using (var context = CreateContext())
        {
            var changed = await CreateService(context).StartAsync(
                _userAId,
                new StartSyncRequest(FixtureScenario: "changed"));
            Assert.Equal(1, changed.Run?.ItemsUpdated);
            Assert.Equal(1, changed.Run?.ItemsSkipped);
            var currentIds = await context.SourceRecords.OrderBy(record => record.SourceEntityId)
                .Select(record => record.Id).ToArrayAsync();
            Assert.Equal(firstIds, currentIds);
            Assert.Equal(2, await context.SourceRecords.CountAsync());
        }
    }

    [Theory]
    [InlineData("unauthorized", SyncFailureKinds.Unauthorized, 1)]
    [InlineData("not_found", SyncFailureKinds.NotFound, 1)]
    [InlineData("invalid_payload", SyncFailureKinds.InvalidPayload, 1)]
    [InlineData("partial", SyncFailureKinds.PartialResponse, 1)]
    public async Task NonRetryableFailure_PreservesLastValidSnapshot(
        string scenario,
        string expectedFailure,
        int expectedAttempts)
    {
        string[] originalHashes;
        DateTime originalSuccess;
        await using (var seedContext = CreateContext())
        {
            var success = await CreateService(seedContext).StartAsync(_userAId, new StartSyncRequest());
            originalSuccess = Assert.IsType<DateTime>(success.Run?.LastSuccessAt);
            originalHashes = await seedContext.SourceRecords.OrderBy(record => record.SourceEntityId)
                .Select(record => record.PayloadHash).ToArrayAsync();
        }

        _time.Advance(TimeSpan.FromHours(1));
        await using var context = CreateContext();
        var failed = await CreateService(context).StartAsync(
            _userAId,
            new StartSyncRequest(FixtureScenario: scenario));

        Assert.Equal(SyncRunStatuses.Failed, failed.Run?.Status);
        Assert.Equal(expectedFailure, failed.Run?.FailureKind);
        Assert.Equal(expectedAttempts, failed.Run?.AttemptCount);
        Assert.Equal(originalSuccess, failed.Run?.LastSuccessAt);
        var hashes = await context.SourceRecords.OrderBy(record => record.SourceEntityId)
            .Select(record => record.PayloadHash).ToArrayAsync();
        Assert.Equal(originalHashes, hashes);
    }

    [Theory]
    [InlineData("rate_limited_once")]
    [InlineData("timeout_once")]
    [InlineData("server_error_once")]
    public async Task RetryableFailure_RecoversAndAppliesExactlyOnce(string scenario)
    {
        await using var context = CreateContext();
        var result = await CreateService(context).StartAsync(
            _userAId,
            new StartSyncRequest(FixtureScenario: scenario));

        Assert.Equal(SyncRunStatuses.Succeeded, result.Run?.Status);
        Assert.Equal(2, result.Run?.AttemptCount);
        Assert.Equal(2, result.Run?.ItemsCreated);
        Assert.Equal(2, await context.SourceRecords.CountAsync());
    }

    [Fact]
    public async Task NotModified_RevalidatesExistingSnapshot_ButRequiresOne()
    {
        await using (var emptyContext = CreateContext())
        {
            var invalid = await CreateService(emptyContext).StartAsync(
                _userBId,
                new StartSyncRequest(FixtureScenario: "not_modified"));
            Assert.Equal(SyncRunStatuses.Failed, invalid.Run?.Status);
            Assert.Equal("not_modified_without_snapshot", invalid.Run?.ErrorCode);
        }

        DateTime fetchedAt;
        await using (var seedContext = CreateContext())
        {
            await CreateService(seedContext).StartAsync(_userAId, new StartSyncRequest());
            fetchedAt = await seedContext.SourceRecords.Select(record => record.FetchedAt).FirstAsync();
        }

        _time.Advance(TimeSpan.FromDays(10));
        await using var context = CreateContext();
        var unchanged = await CreateService(context).StartAsync(
            _userAId,
            new StartSyncRequest(FixtureScenario: "not_modified"));
        var record = await context.SourceRecords.FirstAsync();

        Assert.Equal(SyncRunStatuses.NotModified, unchanged.Run?.Status);
        Assert.Equal(2, unchanged.Run?.ItemsSkipped);
        Assert.Equal(fetchedAt, record.FetchedAt);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, record.ValidatedAt);
        Assert.True(record.ExpiresAt > _time.GetUtcNow().UtcDateTime.AddDays(29));
    }

    [Fact]
    public async Task StatusAndRunDetail_AreOwnerScoped()
    {
        Guid userARunId;
        await using (var seedContext = CreateContext())
        {
            var result = await CreateService(seedContext).StartAsync(_userAId, new StartSyncRequest());
            userARunId = Assert.IsType<Guid>(result.Run?.Id);
        }

        await using var context = CreateContext();
        var service = CreateService(context);
        var statusA = await service.GetStatusAsync(_userAId, "fixture", "metadata");
        var statusB = await service.GetStatusAsync(_userBId, "fixture", "metadata");

        Assert.Equal("current", statusA.Freshness);
        Assert.True(statusA.CanStart);
        Assert.Equal(2, statusA.ValidRecords);
        Assert.Equal("never_synced", statusB.Freshness);
        Assert.True(statusB.CanStart);
        Assert.Equal(0, statusB.ValidRecords);
        Assert.Null(await service.GetRunAsync(_userBId, userARunId));
        Assert.Single(await service.GetRunsAsync(_userAId, null, null, 20));
        Assert.Empty(await service.GetRunsAsync(_userBId, null, null, 20));
    }

    [Fact]
    public async Task PurgeExpired_RemovesOnlyExternalSnapshots()
    {
        Guid characterId;
        await using (var seedContext = CreateContext())
        {
            var manualCharacter = new Character
            {
                Name = "Manual Character",
                Class = "Mage",
                Level = 80,
                OwnerUserId = _userAId,
            };
            seedContext.Characters.Add(manualCharacter);
            await seedContext.SaveChangesAsync();
            characterId = manualCharacter.Id;
            await CreateService(seedContext).StartAsync(_userAId, new StartSyncRequest());
        }

        _time.Advance(TimeSpan.FromDays(31));
        await using var context = CreateContext();
        var purged = await CreateService(context).PurgeExpiredAsync(_userAId, "fixture", "metadata");

        Assert.Equal(2, purged);
        Assert.Empty(await context.SourceRecords.ToListAsync());
        var reloadedCharacter = await context.Characters.SingleAsync(existing => existing.Id == characterId);
        Assert.Equal("Manual Character", reloadedCharacter.Name);
        Assert.Equal(80, reloadedCharacter.Level);
    }

    [Fact]
    public async Task DatabaseConstraint_AllowsOnlyOneActiveRunPerScope()
    {
        await using var context = CreateContext();
        var scope = $"user:{_userAId:N}";
        context.SyncRuns.Add(CreateRunningRun(scope));
        await context.SaveChangesAsync();
        context.SyncRuns.Add(CreateRunningRun(scope));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task UnexpectedProviderFailure_DoesNotLeaveActiveRun()
    {
        await using var context = CreateContext();
        var service = CreateService(context, new ThrowingProvider());

        var result = await service.StartAsync(_userAId, new StartSyncRequest());

        Assert.Equal(SyncRunStatuses.Failed, result.Run?.Status);
        Assert.Equal("sync_internal_error", result.Run?.ErrorCode);
        Assert.False(await context.SyncRuns.AnyAsync(run => run.Status == SyncRunStatuses.Running));
        Assert.Empty(await context.SourceRecords.ToListAsync());
    }

    [Fact]
    public async Task Status_DisablesStartWhenProviderIsNotRegistered()
    {
        await using var context = CreateContext();
        var service = new SyncService(
            context,
            [],
            Options.Create(new SyncSettings()),
            _time);

        var status = await service.GetStatusAsync(_userAId, "fixture", "metadata");

        Assert.False(status.CanStart);
        Assert.Equal("never_synced", status.Freshness);
    }

    [Fact]
    public async Task Cancellation_ReleasesActiveSlotWithoutApplyingRecords()
    {
        await using var context = CreateContext();
        var service = CreateService(context, new CancellingProvider());

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.StartAsync(_userAId, new StartSyncRequest()));

        Assert.Empty(await context.SourceRecords.ToListAsync());
        var run = await context.SyncRuns.SingleAsync();
        Assert.Equal(SyncRunStatuses.Cancelled, run.Status);
        Assert.False(await context.SyncRuns.AnyAsync(existing => existing.Status == SyncRunStatuses.Running));
    }

    [Fact]
    public async Task Migration_FromPreviousBaseline_PreservesExistingRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        Guid characterId;

        await using (var baselineContext = new AppDbContext(options))
        {
            var migrator = baselineContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("20260723123155_AddHouseholdConnections");
            var user = CreateUser("migration@example.test", "Migration User");
            var character = new Character
            {
                Name = "Preserved Character",
                Class = "Druid",
                Level = 80,
                OwnerUserId = user.Id,
            };
            baselineContext.Users.Add(user);
            await baselineContext.SaveChangesAsync();
            await baselineContext.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Characters (Id, Name, Level, Class, Race, Covenant, WarbandId, OwnerUserId, CreatedAt, UpdatedAt)
                VALUES ({character.Id}, {character.Name}, {character.Level}, {character.Class}, {character.Race}, {character.Covenant}, {character.WarbandId}, {character.OwnerUserId}, {character.CreatedAt}, {character.UpdatedAt})
                """);
            characterId = character.Id;
        }

        await using (var upgradedContext = new AppDbContext(options))
        {
            await upgradedContext.Database.MigrateAsync();
            Assert.Equal(upgradedContext.Database.GetMigrations().Count(),
                (await upgradedContext.Database.GetAppliedMigrationsAsync()).Count());
            Assert.Equal("Preserved Character", (await upgradedContext.Characters.SingleAsync(
                character => character.Id == characterId)).Name);
            Assert.Empty(await upgradedContext.SourceRecords.ToListAsync());
            Assert.Empty(await upgradedContext.SyncRuns.ToListAsync());
            Assert.Empty(await upgradedContext.SyncCursors.ToListAsync());
            Assert.Empty(await upgradedContext.MediaAssets.ToListAsync());
            Assert.Empty(await upgradedContext.MediaBlobs.ToListAsync());
            Assert.Empty(await upgradedContext.SourceRecordRevisions.ToListAsync());
            Assert.Empty(await upgradedContext.SyncSchedules.ToListAsync());
            Assert.Empty(await upgradedContext.OwnerDataExports.ToListAsync());
        }
    }

    private SyncService CreateService(AppDbContext context, ISyncProvider? provider = null) => new(
        context,
        [provider ?? new FixtureSyncProvider()],
        Options.Create(new SyncSettings
        {
            MaxAttempts = 3,
            BaseRetryDelayMilliseconds = 0,
            LeaseMinutes = 5,
            RetentionDays = 30,
        }),
        _time);

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        return new AppDbContext(options);
    }

    private static User CreateUser(string email, string userName) => new()
    {
        Email = email,
        UserName = userName,
        PasswordHash = "not-used",
        IsActive = true,
    };

    private SyncRun CreateRunningRun(string scope) => new()
    {
        OwnerUserId = _userAId,
        ScopeKey = scope,
        SourceProvider = "fixture",
        SyncType = "metadata",
        Status = SyncRunStatuses.Running,
        StartedAt = _time.GetUtcNow().UtcDateTime,
        LeaseExpiresAt = _time.GetUtcNow().UtcDateTime.AddMinutes(5),
    };

    private sealed class ManualTimeProvider(DateTimeOffset current) : TimeProvider
    {
        private DateTimeOffset _current = current;

        public override DateTimeOffset GetUtcNow() => _current;

        public void Advance(TimeSpan duration) => _current = _current.Add(duration);
    }

    private sealed class ThrowingProvider : ISyncProvider
    {
        public string Name => "fixture";

        public bool Supports(string syncType) => true;

        public Task<SyncProviderBatchResult> FetchAsync(
            SyncProviderRequest request,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("sensitive provider detail");
    }

    private sealed class CancellingProvider : ISyncProvider
    {
        public string Name => "fixture";

        public bool Supports(string syncType) => true;

        public Task<SyncProviderBatchResult> FetchAsync(
            SyncProviderRequest request,
            CancellationToken cancellationToken = default) =>
            throw new OperationCanceledException(cancellationToken);
    }
}
