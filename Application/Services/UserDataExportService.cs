using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Sync;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class UserDataExportService : IUserDataExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly AppDbContext _context;
    private readonly IMediaService _mediaService;
    private readonly IMediaStorage _storage;
    private readonly SyncSettings _settings;
    private readonly TimeProvider _timeProvider;

    public UserDataExportService(
        AppDbContext context,
        IMediaService mediaService,
        IMediaStorage storage,
        IOptions<SyncSettings> settings,
        TimeProvider timeProvider)
    {
        _context = context;
        _mediaService = mediaService;
        _storage = storage;
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<(CreateOwnerExportResponse? Response, string? Error)> CreateAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(
            candidate => candidate.Id == ownerUserId, cancellationToken);
        if (user == null) return (null, "not_found");

        var warbands = await _context.Warbands.AsNoTracking()
            .Where(warband => warband.OwnerUserId == ownerUserId)
            .OrderBy(warband => warband.SortOrder)
            .Select(warband => new
            {
                warband.Id,
                warband.Name,
                warband.Color,
                warband.SortOrder,
            }).ToListAsync(cancellationToken);
        var motives = await _context.UserMotives.AsNoTracking()
            .Where(motive => motive.OwnerUserId == ownerUserId)
            .OrderBy(motive => motive.Name)
            .Select(motive => new { motive.Id, motive.Name, motive.Color }).ToListAsync(cancellationToken);
        var characters = await _context.Characters.AsNoTracking()
            .Where(character => character.OwnerUserId == ownerUserId)
            .OrderBy(character => character.Name)
            .Select(character => new
            {
                character.Id,
                character.Name,
                character.Level,
                character.Class,
                character.Race,
                character.Covenant,
                character.WarbandId,
                character.CreatedAt,
                character.UpdatedAt,
            }).ToListAsync(cancellationToken);
        var contents = await _context.Contents.AsNoTracking()
            .Where(content => content.OwnerUserId == ownerUserId)
            .OrderBy(content => content.Expansion).ThenBy(content => content.Name)
            .Select(content => new
            {
                content.Id,
                content.Name,
                content.Expansion,
                content.Comment,
                content.AllowedDifficulties,
                content.CreatedAt,
                content.UpdatedAt,
                MotiveIds = content.Motives.Where(motive => motive.OwnerUserId == ownerUserId)
                    .Select(motive => motive.Id).ToList(),
            }).ToListAsync(cancellationToken);
        var trackings = await _context.Trackings.AsNoTracking()
            .Where(tracking => tracking.Character.OwnerUserId == ownerUserId
                && tracking.Content.OwnerUserId == ownerUserId)
            .OrderBy(tracking => tracking.ContentId).ThenBy(tracking => tracking.CharacterId)
            .Select(tracking => new
            {
                tracking.Id,
                tracking.CharacterId,
                tracking.ContentId,
                tracking.Difficulty,
                tracking.Frequency,
                tracking.Status,
                tracking.Comment,
                tracking.LastCompletedAt,
                tracking.CreatedAt,
                tracking.UpdatedAt,
            }).ToListAsync(cancellationToken);
        var schedules = await _context.SyncSchedules.AsNoTracking()
            .Where(schedule => schedule.OwnerUserId == ownerUserId)
            .Select(schedule => new
            {
                schedule.Id,
                schedule.SourceProvider,
                schedule.SyncType,
                schedule.TargetKind,
                schedule.TargetEntityType,
                schedule.TargetEntityId,
                schedule.TargetKey,
                schedule.Enabled,
                schedule.IntervalMinutes,
                schedule.LeadMinutes,
                schedule.NextRunAt,
            }).ToListAsync(cancellationToken);
        var goals = await _context.Goals.AsNoTracking()
            .Where(goal => goal.OwnerUserId == ownerUserId)
            .Include(goal => goal.Steps)
                .ThenInclude(step => step.Requirements)
            .Include(goal => goal.Steps)
                .ThenInclude(step => step.Activities)
                    .ThenInclude(activity => activity.Completions)
            .ToListAsync(cancellationToken);
        var mountOwnerships = await _context.MountOwnerships.AsNoTracking()
            .Where(ownership => ownership.OwnerUserId == ownerUserId)
            .Select(ownership => new
            {
                ownership.Id,
                ownership.MountId,
                ownership.CharacterId,
                ownership.Source,
                ownership.IsOwned,
                ownership.ObservedAt,
                ownership.ExpiresAt,
            }).ToListAsync(cancellationToken);
        var mountAttempts = await _context.Attempts.AsNoTracking()
            .Where(attempt => attempt.OwnerUserId == ownerUserId)
            .Select(attempt => new
            {
                attempt.Id,
                attempt.MountSourceId,
                attempt.CharacterId,
                attempt.AttemptedAt,
                attempt.Source,
                attempt.Note,
            }).ToListAsync(cancellationToken);
        var reputationTracks = await _context.ReputationTracks.AsNoTracking()
            .Where(track => track.OwnerUserId == ownerUserId)
            .Include(track => track.Faction)
            .Include(track => track.Sources)
            .Include(track => track.Rewards)
            .Select(track => new
            {
                track.Id,
                track.FactionId,
                Faction = track.Faction.Name,
                track.Name,
                track.ProgressType,
                track.ScopeType,
                track.CharacterId,
                track.CurrentPoints,
                track.TargetPoints,
                track.CurrentLevel,
                track.TargetLevel,
                track.ParagonThreshold,
                Sources = track.Sources.Select(source => new
                {
                    source.Id,
                    source.Type,
                    source.Name,
                    source.Points,
                    source.LimitPerDay,
                    source.LimitPerWeek,
                    source.MinimumLevel,
                    source.NextResetAt,
                }).ToList(),
                Rewards = track.Rewards.Select(reward => new
                {
                    reward.Id,
                    reward.RewardType,
                    reward.Name,
                    reward.RequiredLevel,
                    reward.ReferenceId,
                    reward.IsClaimed,
                }).ToList(),
            }).ToListAsync(cancellationToken);
        var reputationProgress = await _context.ReputationProgress.AsNoTracking()
            .Where(progress => progress.OwnerUserId == ownerUserId)
            .Select(progress => new
            {
                progress.Id,
                progress.ReputationTrackId,
                progress.CurrentPoints,
                progress.CurrentLevel,
                progress.Source,
                progress.ObservedAt,
                progress.Note,
            }).ToListAsync(cancellationToken);
        var addonImports = await _context.AddonImports.AsNoTracking()
            .Where(import => import.OwnerUserId == ownerUserId)
            .Include(import => import.Observations)
            .ToListAsync(cancellationToken);
        var appearanceOwnerships = await _context.AppearanceOwnerships.AsNoTracking()
            .Where(ownership => ownership.OwnerUserId == ownerUserId)
            .Select(ownership => new
            {
                ownership.Id,
                ownership.AppearanceId,
                ownership.CharacterId,
                ownership.IsCollected,
                ownership.IsUsable,
                ownership.Source,
                ownership.ObservedAt,
                ownership.ExpiresAt,
            }).ToListAsync(cancellationToken);
        var hubs = await _context.CharacterHubs.AsNoTracking()
            .Where(hub => hub.OwnerUserId == ownerUserId)
            .Include(hub => hub.Buildings)
            .Include(hub => hub.Missions)
            .Include(hub => hub.WorkOrders)
            .Include(hub => hub.Champions)
            .Include(hub => hub.Advancements)
            .ToListAsync(cancellationToken);

        var export = new OwnerDataExport
        {
            OwnerUserId = ownerUserId,
            Status = ExportStatuses.Ready,
            CreatedAt = UtcNow(),
            ExpiresAt = UtcNow().AddDays(Math.Max(1, _settings.ExportRetentionDays)),
        };
        export.StorageKey = $"exports/{ownerUserId:N}/{export.Id:N}.zip";
        var path = _storage.ResolvePath(export.StorageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                using var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true);
                await WriteEntryAsync(archive, "manifest.json", new
                {
                    schemaVersion = 1,
                    export.CreatedAt,
                    includes = new[]
                    {
                        "account", "character-groups", "characters", "motives", "contents", "trackings",
                        "schedules", "goals", "mount-ownerships", "mount-attempts", "reputation-tracks",
                        "reputation-progress", "addon-imports", "appearance-ownerships", "character-hubs",
                    },
                    excludes = new[] { "passwords", "tokens", "external-snapshots", "media-blobs" },
                }, cancellationToken);
                await WriteEntryAsync(archive, "account.json", new { user.Id, user.Email, user.UserName }, cancellationToken);
                await WriteEntryAsync(archive, "character-groups.json", warbands, cancellationToken);
                await WriteEntryAsync(archive, "characters.json", characters, cancellationToken);
                await WriteEntryAsync(archive, "motives.json", motives, cancellationToken);
                await WriteEntryAsync(archive, "contents.json", contents, cancellationToken);
                await WriteEntryAsync(archive, "trackings.json", trackings, cancellationToken);
                await WriteEntryAsync(archive, "schedules.json", schedules, cancellationToken);
                await WriteEntryAsync(archive, "goals.json", goals.Select(goal => new
                {
                    goal.Id,
                    goal.Name,
                    goal.Description,
                    goal.ScopeType,
                    goal.PreferredCharacterId,
                    goal.CharacterGroupId,
                    goal.Priority,
                    goal.IsArchived,
                    Steps = goal.Steps.OrderBy(step => step.SortOrder).Select(step => new
                    {
                        step.Id,
                        step.Name,
                        step.Description,
                        step.SortOrder,
                        step.CompletionMode,
                        step.ResetRuleId,
                        Requirements = step.Requirements.Select(requirement => new
                        {
                            requirement.Id,
                            requirement.GroupKey,
                            requirement.Kind,
                            requirement.ReferenceType,
                            requirement.ReferenceId,
                            requirement.ReferenceValue,
                            requirement.IsSatisfied,
                        }),
                        Activities = step.Activities.Select(activity => new
                        {
                            activity.Id,
                            activity.CharacterId,
                            activity.Name,
                            activity.Description,
                            activity.Priority,
                            activity.Status,
                            activity.ResetFrequency,
                            activity.NextResetAt,
                            Completions = activity.Completions.Where(completion => completion.OwnerUserId == ownerUserId).Select(completion => new
                            {
                                completion.Id,
                                completion.Action,
                                completion.Note,
                                completion.CompletedAt,
                                completion.UndoneAt,
                            }),
                        }),
                    }),
                }), cancellationToken);
                await WriteEntryAsync(archive, "mount-ownerships.json", mountOwnerships, cancellationToken);
                await WriteEntryAsync(archive, "mount-attempts.json", mountAttempts, cancellationToken);
                await WriteEntryAsync(archive, "reputation-tracks.json", reputationTracks, cancellationToken);
                await WriteEntryAsync(archive, "reputation-progress.json", reputationProgress, cancellationToken);
                await WriteEntryAsync(archive, "addon-imports.json", addonImports.Select(import => new
                {
                    import.Id,
                    import.AddonVersion,
                    import.GameBuild,
                    import.Locale,
                    import.CharacterExternalId,
                    import.ExportedAt,
                    import.ImportedAt,
                    import.EventCount,
                    import.Status,
                    Observations = import.Observations.Select(observation => new
                    {
                        observation.Id,
                        observation.EventType,
                        observation.ExternalId,
                        observation.ValueJson,
                        observation.ObservedAt,
                    }),
                }), cancellationToken);
                await WriteEntryAsync(archive, "appearance-ownerships.json", appearanceOwnerships, cancellationToken);
                await WriteEntryAsync(archive, "character-hubs.json", hubs.Select(hub => new
                {
                    hub.Id,
                    hub.CharacterId,
                    hub.HubType,
                    hub.Level,
                    hub.ResourceAmount,
                    hub.LastObservedAt,
                    hub.Buildings,
                    hub.Missions,
                    hub.WorkOrders,
                    hub.Champions,
                    hub.Advancements,
                }), cancellationToken);
                await file.FlushAsync(cancellationToken);
            }
            File.Move(temporaryPath, path, overwrite: true);
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            export.ContentHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            export.ByteLength = bytes.LongLength;
            _context.OwnerDataExports.Add(export);
            await _context.SaveChangesAsync(cancellationToken);
            return (ToResponse(export), null);
        }
        catch (OperationCanceledException)
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            if (File.Exists(path)) File.Delete(path);
            throw;
        }
        catch
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            if (File.Exists(path)) File.Delete(path);
            return (null, "export_failed");
        }
    }

    public async Task<OwnerExportFileDescriptor?> GetFileAsync(
        Guid ownerUserId,
        Guid exportId,
        CancellationToken cancellationToken = default)
    {
        var export = await _context.OwnerDataExports.AsNoTracking().FirstOrDefaultAsync(candidate =>
            candidate.Id == exportId
            && candidate.OwnerUserId == ownerUserId
            && candidate.Status == ExportStatuses.Ready
            && candidate.ExpiresAt > UtcNow(), cancellationToken);
        if (export == null) return null;
        var path = _storage.ResolvePath(export.StorageKey);
        return File.Exists(path)
            ? new OwnerExportFileDescriptor(path, $"warcraftarchive-export-{export.Id:N}.zip", export.ByteLength, export.ContentHash)
            : null;
    }

    public async Task<(int PurgedRecords, string? Error)> PurgeExternalAsync(
        Guid ownerUserId,
        ExternalPurgeRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!request.Confirm) return (0, "confirmation_required");
        var export = await _context.OwnerDataExports.FirstOrDefaultAsync(candidate =>
            candidate.Id == request.OwnerDataExportId
            && candidate.OwnerUserId == ownerUserId
            && candidate.Status == ExportStatuses.Ready
            && candidate.UsedAt == null
            && candidate.ExpiresAt > UtcNow(), cancellationToken);
        if (export == null) return (0, "export_required");

        if (string.IsNullOrWhiteSpace(request.Provider) || string.IsNullOrWhiteSpace(request.SyncType))
            return (0, "invalid_provider");
        var provider = request.Provider.Trim().ToLowerInvariant();
        var syncType = request.SyncType.Trim().ToLowerInvariant();
        var scope = request.Scope;
        var targetKey = NormalizeTargetKey(scope);
        if (targetKey == null) return (0, "invalid_scope");
        if (await _context.SyncRuns.AnyAsync(run => run.OwnerUserId == ownerUserId
            && run.SourceProvider == provider
            && run.SyncType == syncType
            && run.TargetKey == targetKey
            && (run.Status == SyncRunStatuses.Queued || run.Status == SyncRunStatuses.Running), cancellationToken))
            return (0, "sync_active");

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var query = _context.SourceRecords.Where(record => record.OwnerUserId == ownerUserId
            && record.SourceProvider == provider
            && record.SyncType == syncType
            && record.TargetKey == targetKey);
        var count = await query.CountAsync(cancellationToken);
        await query.ExecuteDeleteAsync(cancellationToken);
        await _context.SyncCursors.Where(cursor => cursor.OwnerUserId == ownerUserId
            && cursor.SourceProvider == provider
            && cursor.SyncType == syncType
            && cursor.TargetKey == targetKey).ExecuteDeleteAsync(cancellationToken);
        await _context.SyncSchedules.Where(schedule => schedule.OwnerUserId == ownerUserId
            && schedule.SourceProvider == provider
            && schedule.SyncType == syncType
            && schedule.TargetKey == targetKey).ExecuteDeleteAsync(cancellationToken);
        export.Status = ExportStatuses.Used;
        export.UsedAt = UtcNow();
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _mediaService.RemoveOrphanedBlobsAsync(cancellationToken);
        return (count, null);
    }

    public async Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default)
    {
        var expired = await _context.OwnerDataExports
            .Where(export => export.ExpiresAt <= UtcNow())
            .ToListAsync(cancellationToken);
        var removed = 0;
        foreach (var export in expired)
        {
            var path = _storage.ResolvePath(export.StorageKey);
            if (File.Exists(path)) File.Delete(path);
            _context.OwnerDataExports.Remove(export);
            removed++;
        }
        if (removed > 0) await _context.SaveChangesAsync(cancellationToken);
        return removed;
    }

    private static async Task WriteEntryAsync(
        ZipArchive archive,
        string name,
        object value,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Fastest);
        await using var stream = entry.Open();
        await JsonSerializer.SerializeAsync(stream, value, JsonOptions, cancellationToken);
    }

    private static string? NormalizeTargetKey(RefreshScopeRequest? scope)
    {
        var kind = (scope?.Kind ?? SyncTargetKinds.Catalog).Trim().ToLowerInvariant();
        var entityType = string.IsNullOrWhiteSpace(scope?.EntityType) ? null : scope.EntityType.Trim().ToLowerInvariant();
        var entityId = string.IsNullOrWhiteSpace(scope?.EntityId) ? null : scope.EntityId.Trim();
        return kind switch
        {
            SyncTargetKinds.Catalog when entityType == null && entityId == null => SyncTargetKinds.Catalog,
            SyncTargetKinds.Category when entityType != null && entityId == null => $"category:{entityType}",
            SyncTargetKinds.Entity when entityType != null && entityId != null => $"entity:{entityType}:{entityId}",
            _ => null,
        };
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private static CreateOwnerExportResponse ToResponse(OwnerDataExport export) => new(
        export.Id,
        export.Status,
        export.CreatedAt,
        export.ExpiresAt,
        export.ByteLength,
        export.ContentHash);
}
