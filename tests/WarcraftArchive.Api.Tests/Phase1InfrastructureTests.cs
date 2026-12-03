using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;
using WarcraftArchive.Api.Domain.Sync;
using WarcraftArchive.Api.Infrastructure.ExternalServices;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Infrastructure.Storage;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class Phase1InfrastructureTests
{
    [Fact]
    public async Task Queue_ProcessesRevisions_AndKeepsRunDurable()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser("queue@example.test", "Queue User");
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 8, 27, 10, 0, 0, TimeSpan.Zero));
        var service = CreateSyncService(context, time);

        var queued = await service.QueueAsync(user.Id, new StartSyncRequest());

        Assert.Equal(SyncRunStatuses.Queued, queued.Run?.Status);
        Assert.Null(queued.Run?.StartedAt);
        Assert.Empty(await context.SourceRecords.ToListAsync());

        var processed = await service.ProcessNextQueuedAsync();

        Assert.Equal(SyncRunStatuses.Succeeded, processed?.Status);
        Assert.Equal(2, await context.SourceRecords.CountAsync());
        Assert.Equal(2, await context.SourceRecordRevisions.CountAsync());
        Assert.Equal(1, await context.SourceRecordRevisions.MaxAsync(revision => revision.RevisionNumber));

        var changed = await service.StartAsync(user.Id, new StartSyncRequest(FixtureScenario: "changed"));
        Assert.Equal(SyncRunStatuses.Succeeded, changed.Run?.Status);
        Assert.Equal(2, await context.SourceRecordRevisions.MaxAsync(revision => revision.RevisionNumber));
        var revision = await context.SourceRecordRevisions
            .OrderByDescending(candidate => candidate.RevisionNumber)
            .FirstAsync();
        Assert.Contains("/version", revision.ChangedPathsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Schedule_QueuesRun_AndCancellationReleasesSlot()
    {
        await using var connection = await OpenConnectionAsync();
        await using var context = await CreateContextAsync(connection);
        var user = CreateUser("schedule@example.test", "Schedule User");
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 8, 27, 10, 0, 0, TimeSpan.Zero));
        var sync = CreateSyncService(context, time);
        var schedule = await sync.UpsertScheduleAsync(user.Id, null, new SyncScheduleRequest(
            IntervalMinutes: 60,
            LeadMinutes: 5));
        Assert.NotNull(schedule);
        var persistedSchedule = await context.SyncSchedules.SingleAsync();
        persistedSchedule.NextRunAt = time.GetUtcNow().UtcDateTime.AddMinutes(-1);
        await context.SaveChangesAsync();

        var maintenance = new SyncMaintenanceService(
            context,
            sync,
            new NoopMediaService(),
            new NoopExportService(),
            Options.Create(new SyncSettings { MaxDueCursorsPerPass = 10 }),
            time);
        var result = await maintenance.RunOnceAsync();

        Assert.Equal(1, result.QueuedRuns);
        var run = await context.SyncRuns.SingleAsync();
        Assert.Equal(SyncRunStatuses.Queued, run.Status);
        var cancellation = await sync.CancelAsync(user.Id, run.Id);
        Assert.Equal(SyncRunStatuses.Queued, cancellation.Run?.Status);

        var processed = await sync.ProcessNextQueuedAsync();
        Assert.Equal(SyncRunStatuses.Cancelled, processed?.Status);
        Assert.False(await context.SyncRuns.AnyAsync(candidate =>
            candidate.Status == SyncRunStatuses.Queued || candidate.Status == SyncRunStatuses.Running));
    }

    [Fact]
    public async Task ProviderHttpClient_RetriesRateLimit_AndRejectsUnapprovedHosts()
    {
        var calls = 0;
        using var handler = new DelegateHandler(_ =>
        {
            calls++;
            if (calls == 1)
            {
                var limited = new HttpResponseMessage((HttpStatusCode)429);
                limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return limited;
            }
            return CreatePngResponse();
        });
        var client = new ProviderHttpClient(
            new TestHttpClientFactory(handler),
            Options.Create(new ProviderHttpSettings
            {
                MaxAttempts = 2,
                BaseRetryDelayMilliseconds = 0,
                AllowedHosts = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["fixture"] = ["media.example.test"],
                },
            }),
            TimeProvider.System);

        var success = await client.GetAsync("fixture", new Uri("https://media.example.test/image.png"));
        var rejected = await client.GetAsync("fixture", new Uri("https://not-approved.test/image.png"));

        Assert.True(success.IsSuccess);
        Assert.Equal(2, calls);
        Assert.Equal("provider_host_not_allowed", rejected.ErrorCode);
    }

    [Fact]
    public async Task MediaService_DeduplicatesBlob_ServesLocally_AndEnforcesOwner()
    {
        var root = Path.Combine(Path.GetTempPath(), $"warcraftarchive-media-{Guid.NewGuid():N}");
        try
        {
            await using var connection = await OpenConnectionAsync();
            await using var context = await CreateContextAsync(connection);
            var owner = CreateUser("media@example.test", "Media User");
            var other = CreateUser("other-media@example.test", "Other Media User");
            var firstRecord = CreateSourceRecord(owner, "mount-1");
            var secondRecord = CreateSourceRecord(owner, "mount-2");
            var foreignRecord = CreateSourceRecord(other, "mount-3");
            const string sourceUrl = "https://media.example.test/image.png";
            firstRecord.MediaAssets.Add(new MediaAsset { SourceUrl = sourceUrl, Role = "primary" });
            secondRecord.MediaAssets.Add(new MediaAsset { SourceUrl = sourceUrl, Role = "primary" });
            foreignRecord.MediaAssets.Add(new MediaAsset { SourceUrl = sourceUrl, Role = "primary" });
            context.AddRange(owner, other, firstRecord, secondRecord, foreignRecord);
            await context.SaveChangesAsync();

            using var handler = new DelegateHandler(_ => CreatePngResponse());
            var providerClient = new ProviderHttpClient(
                new TestHttpClientFactory(handler),
                Options.Create(new ProviderHttpSettings
                {
                    AllowedHosts = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["fixture"] = ["media.example.test"],
                    },
                    BaseRetryDelayMilliseconds = 0,
                }),
                TimeProvider.System);
            var storage = new FileSystemMediaStorage(Options.Create(new MediaStorageSettings
            {
                RootPath = root,
                MaxBytes = 1024,
            }));
            var service = new MediaService(
                context,
                providerClient,
                storage,
                Options.Create(new MediaStorageSettings { RootPath = root, MaxBytes = 1024 }),
                Options.Create(new SyncSettings { RetentionDays = 30, LeaseMinutes = 5 }),
                TimeProvider.System);

            var assets = await context.MediaAssets
                .Where(asset => asset.SourceRecord.OwnerUserId == owner.Id)
                .OrderBy(asset => asset.SourceRecord.SourceEntityId)
                .ToListAsync();
            var first = await service.IngestAsync(owner.Id, assets[0].Id);
            var second = await service.IngestAsync(owner.Id, assets[1].Id);
            var file = await service.GetFileAsync(owner.Id, assets[0].Id);
            var foreignFile = await service.GetFileAsync(other.Id, assets[0].Id);

            Assert.True(first.Response != null, first.Error);
            Assert.True(second.Response != null, second.Error);
            Assert.Equal("ready", first.Response?.Status);
            Assert.Equal("ready", second.Response?.Status);
            Assert.Single(await context.MediaBlobs.ToListAsync());
            Assert.NotNull(file);
            Assert.True(File.Exists(file!.Path));
            Assert.Null(foreignFile);
            Assert.Equal(2, await context.MediaAssets.CountAsync(asset => asset.MediaBlobId != null));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MediaCleanupPreservesCharacterAndCatalogImageFilesReferencedDirectly()
    {
        var root = Path.Combine(Path.GetTempPath(), $"warcraftarchive-media-reference-{Guid.NewGuid():N}");
        try
        {
            await using var connection = await OpenConnectionAsync();
            await using var context = await CreateContextAsync(connection);
            var owner = CreateUser("media-reference@example.test", "Media Reference");
            var character = new Character { OwnerUserId = owner.Id, Name = "Portrait", Class = "Mage", ImageStorageKey = "media/sha256/aa/bb/character.jpg", ImageContentType = "image/jpeg", ImageHash = new string('a', 64), ImageFetchedAt = DateTime.UtcNow };
            context.AddRange(owner, character);
            await context.SaveChangesAsync();
            var storage = new FileSystemMediaStorage(Options.Create(new MediaStorageSettings { RootPath = root, MaxBytes = 1024 }));
            var imagePath = storage.ResolvePath(character.ImageStorageKey);
            Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
            await File.WriteAllBytesAsync(imagePath, [0xff, 0xd8, 0xff, 0xd9]);
            var service = new MediaService(context, new ProviderHttpClient(new TestHttpClientFactory(new DelegateHandler(_ => CreatePngResponse())), Options.Create(new ProviderHttpSettings()), TimeProvider.System), storage, Options.Create(new MediaStorageSettings { RootPath = root, MaxBytes = 1024 }), Options.Create(new SyncSettings()), TimeProvider.System);

            await service.RemoveOrphanedBlobsAsync();

            Assert.True(File.Exists(imagePath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task OwnerExport_ExcludesSecrets_AndAuthorizesExternalPurge()
    {
        var root = Path.Combine(Path.GetTempPath(), $"warcraftarchive-export-{Guid.NewGuid():N}");
        try
        {
            await using var connection = await OpenConnectionAsync();
            await using var context = await CreateContextAsync(connection);
            var owner = CreateUser("export@example.test", "Export User");
            var other = CreateUser("other-export@example.test", "Other Export User");
            context.AddRange(owner, other);
            await context.SaveChangesAsync();
            var warband = new Warband { OwnerUserId = owner.Id, Name = "Export Group", SortOrder = 1 };
            var motive = new UserMotive { OwnerUserId = owner.Id, Name = "Mounts", Color = "#ffffff" };
            var character = new Character
            {
                OwnerUserId = owner.Id,
                Name = "Export Character",
                Class = "Druid",
                Level = 80,
                Warband = warband,
            };
            var content = new Content
            {
                OwnerUserId = owner.Id,
                Name = "Export Raid",
                Expansion = "The War Within",
                AllowedDifficulties = (int)DifficultyFlags.Normal,
            };
            content.Motives.Add(motive);
            var tracking = new Tracking
            {
                Character = character,
                Content = content,
                Difficulty = DifficultyFlags.Normal,
                Frequency = Frequency.Weekly,
                Status = TrackingStatus.Pending,
            };
            context.AddRange(warband, motive, character, content, tracking);
            context.Add(CreateSourceRecord(owner, "external-1"));
            context.Add(CreateSourceRecord(other, "external-2"));
            context.SyncCursors.Add(new SyncCursor
            {
                OwnerUserId = owner.Id,
                ScopeKey = $"user:{owner.Id:N}",
                SourceProvider = "fixture",
                SyncType = "metadata",
                TargetKind = SyncTargetKinds.Catalog,
                TargetKey = SyncTargetKinds.Catalog,
            });
            context.SyncSchedules.Add(new SyncSchedule
            {
                OwnerUserId = owner.Id,
                ScopeKey = $"user:{owner.Id:N}",
                SourceProvider = "fixture",
                SyncType = "metadata",
                TargetKind = SyncTargetKinds.Catalog,
                TargetKey = SyncTargetKinds.Catalog,
                NextRunAt = DateTime.UtcNow.AddDays(1),
            });
            await context.SaveChangesAsync();

            var storage = new FileSystemMediaStorage(Options.Create(new MediaStorageSettings { RootPath = root }));
            var service = new UserDataExportService(
                context,
                new NoopMediaService(),
                storage,
                Options.Create(new SyncSettings { ExportRetentionDays = 7 }),
                TimeProvider.System);

            var created = await service.CreateAsync(owner.Id);
            Assert.NotNull(created.Response);
            var file = await service.GetFileAsync(owner.Id, created.Response!.Id);
            Assert.NotNull(file);
            using (var archive = ZipFile.OpenRead(file!.Path))
            {
                var account = await ReadEntryAsync(archive, "account.json");
                var manifest = await ReadEntryAsync(archive, "manifest.json");
                Assert.Contains("export@example.test", account, StringComparison.Ordinal);
                Assert.DoesNotContain("PasswordHash", account, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("not-exported", account, StringComparison.Ordinal);
                Assert.Contains("external-snapshots", manifest, StringComparison.Ordinal);
            }

            var withoutConfirmation = await service.PurgeExternalAsync(owner.Id,
                new ExternalPurgeRequest(OwnerDataExportId: created.Response.Id));
            Assert.Equal("confirmation_required", withoutConfirmation.Error);
            var purged = await service.PurgeExternalAsync(owner.Id, new ExternalPurgeRequest(
                Provider: "fixture",
                SyncType: "metadata",
                OwnerDataExportId: created.Response.Id,
                Confirm: true));

            Assert.Equal(1, purged.PurgedRecords);
            Assert.Null(purged.Error);
            Assert.Empty(await context.SourceRecords.Where(record => record.OwnerUserId == owner.Id).ToListAsync());
            Assert.Single(await context.SourceRecords.Where(record => record.OwnerUserId == other.Id).ToListAsync());
            Assert.Empty(await context.SyncCursors.Where(cursor => cursor.OwnerUserId == owner.Id).ToListAsync());
            Assert.Empty(await context.SyncSchedules.Where(schedule => schedule.OwnerUserId == owner.Id).ToListAsync());
            Assert.Equal(ExportStatuses.Used, await context.OwnerDataExports
                .Where(export => export.Id == created.Response.Id)
                .Select(export => export.Status).SingleAsync());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static SyncService CreateSyncService(AppDbContext context, TimeProvider timeProvider) => new(
        context,
        [new FixtureSyncProvider()],
        Options.Create(new SyncSettings
        {
            MaxAttempts = 3,
            BaseRetryDelayMilliseconds = 0,
            LeaseMinutes = 5,
            RetentionDays = 30,
            RevalidationIntervalMinutes = 60,
        }),
        timeProvider);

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

    private static User CreateUser(string email, string userName) => new()
    {
        Email = email,
        UserName = userName,
        PasswordHash = "not-exported",
        IsActive = true,
    };

    private static SourceRecord CreateSourceRecord(User owner, string entityId) => new()
    {
        OwnerUser = owner,
        OwnerUserId = owner.Id,
        ScopeKey = $"user:{owner.Id:N}",
        SourceProvider = "fixture",
        SyncType = "metadata",
        TargetKey = SyncTargetKinds.Catalog,
        SourceEntityType = "mount",
        SourceEntityId = entityId,
        Namespace = "static-eu",
        Locale = "es_ES",
        PayloadHash = "hash",
        PayloadJson = "{\"kind\":\"mount\"}",
        CurrentRevisionNumber = 1,
        FetchedAt = DateTime.UtcNow,
        ValidatedAt = DateTime.UtcNow,
        ExpiresAt = DateTime.UtcNow.AddDays(30),
        LicenseOrPolicy = "fixture-development-only",
        IsAvailable = true,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };

    private static HttpResponseMessage CreatePngResponse()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return response;
    }

    private static async Task<string> ReadEntryAsync(ZipArchive archive, string name)
    {
        await using var stream = archive.GetEntry(name)!.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private sealed class ManualTimeProvider(DateTimeOffset current) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => current;
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(handler(request));
    }

    private sealed class TestHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class NoopMediaService : IMediaService
    {
        public Task<(MediaIngestResponse? Response, string? Error)> IngestAsync(Guid ownerUserId, Guid assetId, CancellationToken cancellationToken = default) =>
            Task.FromResult<(MediaIngestResponse?, string?)>((null, "not_implemented"));

        public Task<MediaFileDescriptor?> GetFileAsync(Guid ownerUserId, Guid assetId, CancellationToken cancellationToken = default) =>
            Task.FromResult<MediaFileDescriptor?>(null);

        public Task<int> ProcessPendingAsync(int take, CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<int> RemoveOrphanedBlobsAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }

    private sealed class NoopExportService : IUserDataExportService
    {
        public Task<(CreateOwnerExportResponse? Response, string? Error)> CreateAsync(Guid ownerUserId, CancellationToken cancellationToken = default) =>
            Task.FromResult<(CreateOwnerExportResponse?, string?)>((null, "not_implemented"));

        public Task<OwnerExportFileDescriptor?> GetFileAsync(Guid ownerUserId, Guid exportId, CancellationToken cancellationToken = default) =>
            Task.FromResult<OwnerExportFileDescriptor?>(null);

        public Task<(int PurgedRecords, string? Error)> PurgeExternalAsync(Guid ownerUserId, ExternalPurgeRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult((0, (string?)"not_implemented"));

        public Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
