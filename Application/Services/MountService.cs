using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Mounts;
using WarcraftArchive.Api.Domain.Entities.Goals;
using WarcraftArchive.Api.Infrastructure.Persistence;
using System.Text.Json;

namespace WarcraftArchive.Api.Application.Services;

public sealed class MountService : IMountService
{
    private static readonly HashSet<string> SourceTypes = ["vendor", "reputation", "quest", "achievement", "boss", "rare", "profession", "event"];
    private static readonly HashSet<string> DropRateTypes = ["official", "community_estimate", "personal_observation"];
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly ICatalogService? _catalogService;

    public MountService(AppDbContext context, TimeProvider timeProvider, ICatalogService? catalogService = null)
    {
        _context = context;
        _timeProvider = timeProvider;
        _catalogService = catalogService;
    }

    public async Task<IReadOnlyList<MountResponse>> GetAllAsync(Guid ownerUserId, bool missingOnly = false, CancellationToken cancellationToken = default)
    {
        var mounts = await Query()
            .Where(mount => mount.Ownerships.Any(ownership => ownership.OwnerUserId == ownerUserId))
            .OrderBy(mount => mount.Name)
            .ToListAsync(cancellationToken);
        var collectedIds = (await _context.MountCollectionRecords.AsNoTracking()
            .Where(record => record.OwnerUserId == ownerUserId && record.IsOwned && record.ExpiresAt > UtcNow())
            .Select(record => record.ExternalId).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var result = mounts.Select(mount => ToResponse(mount, ownerUserId, collectedIds)).ToList();
        return missingOnly ? result.Where(mount => !mount.IsOwned).ToArray() : result;
    }

    public async Task<MountResponse?> GetAsync(Guid ownerUserId, Guid mountId, CancellationToken cancellationToken = default)
    {
        var mount = await Query().FirstOrDefaultAsync(candidate => candidate.Id == mountId, cancellationToken);
        if (mount == null) return null;
        var collectedIds = (await _context.MountCollectionRecords.AsNoTracking()
            .Where(record => record.OwnerUserId == ownerUserId && record.IsOwned && record.ExpiresAt > UtcNow())
            .Select(record => record.ExternalId).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        return ToResponse(mount, ownerUserId, collectedIds);
    }

    public async Task<MountResponse?> CreateAsync(Guid ownerUserId, CreateMountRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ExternalId) || string.IsNullOrWhiteSpace(request.Name)) return null;
        if (await _context.Mounts.AnyAsync(mount => mount.ExternalId == request.ExternalId.Trim(), cancellationToken)) return null;
        var now = UtcNow();
        var mount = new Mount
        {
            ExternalId = request.ExternalId.Trim(),
            Name = request.Name.Trim(),
            Description = Trim(request.Description, 4000),
            IconUrl = SafeUrl(request.IconUrl),
            CreatedAt = now,
            UpdatedAt = now,
        };
        _context.Mounts.Add(mount);
        await SaveChangesWithRetryAsync(cancellationToken);
        return await GetAsync(ownerUserId, mount.Id, cancellationToken);
    }

    public async Task<MountResponse?> FollowCatalogMountAsync(Guid ownerUserId, FollowCatalogMountRequest request, CancellationToken cancellationToken = default)
    {
        var catalog = await _context.CatalogEntries.FirstOrDefaultAsync(entry =>
            entry.Id == request.CatalogEntryId && entry.EntityType == "mount", cancellationToken);
        if (catalog == null) return null;
        if (_catalogService != null && string.IsNullOrWhiteSpace(catalog.LocalImageStorageKey))
        {
            try
            {
                await _catalogService.ResolveDetailAsync(catalog.Id, cancellationToken);
                catalog = await _context.CatalogEntries.FirstOrDefaultAsync(entry => entry.Id == request.CatalogEntryId, cancellationToken) ?? catalog;
            }
            catch (HttpRequestException)
            {
                // Following remains available from the local index when Blizzard is unavailable.
            }
        }
        var externalId = $"catalog:{catalog.SourceProvider}:{catalog.ExternalId}";
        var mount = await Query().FirstOrDefaultAsync(candidate => candidate.ExternalId == externalId, cancellationToken);
        if (mount == null)
        {
            mount = new Mount
            {
                CatalogEntryId = catalog.Id,
                ExternalId = externalId,
                Name = catalog.Name,
                Description = catalog.Description,
                IconUrl = catalog.LocalImageStorageKey == null ? null : $"/api/catalog/{catalog.Id}/image",
                IsAvailable = catalog.IsAvailable,
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            };
            _context.Mounts.Add(mount);
        }
        UpdateFromCatalog(mount, catalog);
        var followed = await _context.MountOwnerships.FirstOrDefaultAsync(ownership =>
            ownership.OwnerUserId == ownerUserId
            && ownership.MountId == mount.Id
            && ownership.CharacterId == null
            && ownership.Source == "follow", cancellationToken);
        if (followed == null)
        {
            _context.MountOwnerships.Add(new MountOwnership
            {
                Mount = mount,
                OwnerUserId = ownerUserId,
                Source = "follow",
                IsOwned = false,
                ObservedAt = UtcNow(),
                ExpiresAt = DateTime.MaxValue,
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            });
        }
        var isOwnedInCollection = await _context.MountCollectionRecords.AnyAsync(record =>
            record.OwnerUserId == ownerUserId && record.ExternalId == catalog.ExternalId && record.IsOwned,
            cancellationToken);
        if (isOwnedInCollection && !await _context.MountOwnerships.AnyAsync(ownership =>
            ownership.OwnerUserId == ownerUserId && ownership.MountId == mount.Id && ownership.Source == "blizzard",
            cancellationToken))
        {
            _context.MountOwnerships.Add(new MountOwnership
            {
                Mount = mount,
                OwnerUserId = ownerUserId,
                Source = "blizzard",
                IsOwned = true,
                ObservedAt = UtcNow(),
                ExpiresAt = UtcNow().AddDays(30),
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            });
        }
        await EnsureFarmActivityAsync(ownerUserId, mount, isOwnedInCollection, cancellationToken);
        await SaveChangesWithRetryAsync(cancellationToken);
        return await GetAsync(ownerUserId, mount.Id, cancellationToken);
    }

    public async Task<MountResponse?> RefreshFromCatalogAsync(Guid ownerUserId, Guid mountId, CancellationToken cancellationToken = default)
    {
        var mount = await Query().FirstOrDefaultAsync(candidate => candidate.Id == mountId
            && candidate.Ownerships.Any(ownership => ownership.OwnerUserId == ownerUserId), cancellationToken);
        if (mount == null || mount.CatalogEntryId == Guid.Empty || _catalogService == null) return null;
        await _catalogService.ResolveDetailAsync(mount.CatalogEntryId, cancellationToken);
        var catalog = await _context.CatalogEntries.FirstOrDefaultAsync(entry => entry.Id == mount.CatalogEntryId, cancellationToken);
        if (catalog == null) return null;
        UpdateFromCatalog(mount, catalog);
        var isOwnedInCollection = await _context.MountCollectionRecords.AnyAsync(record =>
            record.OwnerUserId == ownerUserId
            && record.ExternalId == catalog.ExternalId
            && record.IsOwned
            && record.ExpiresAt > UtcNow(), cancellationToken);
        if (isOwnedInCollection && !await _context.MountOwnerships.AnyAsync(ownership =>
            ownership.OwnerUserId == ownerUserId
            && ownership.MountId == mount.Id
            && ownership.Source == "blizzard", cancellationToken))
        {
            _context.MountOwnerships.Add(new MountOwnership
            {
                Mount = mount,
                OwnerUserId = ownerUserId,
                Source = "blizzard",
                IsOwned = true,
                ObservedAt = UtcNow(),
                ExpiresAt = UtcNow().AddDays(30),
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            });
        }
        await EnsureFarmActivityAsync(ownerUserId, mount, isOwnedInCollection, cancellationToken);
        await SaveChangesWithRetryAsync(cancellationToken);
        return await GetAsync(ownerUserId, mount.Id, cancellationToken);
    }

    public async Task<MountSourceResponse?> AddSourceAsync(Guid ownerUserId, Guid mountId, CreateMountSourceRequest request, CancellationToken cancellationToken = default)
    {
        if (!SourceTypes.Contains(request.Type.Trim().ToLowerInvariant()) || string.IsNullOrWhiteSpace(request.Name)) return null;
        if (request.DropRate is < 0 or > 1 || request.DropRateType != null && !DropRateTypes.Contains(request.DropRateType)) return null;
        var mount = await Query().FirstOrDefaultAsync(candidate => candidate.Id == mountId, cancellationToken);
        if (mount == null) return null;
        if (request.CharacterId.HasValue && !await OwnsCharacterAsync(ownerUserId, request.CharacterId.Value, cancellationToken)) return null;
        var now = UtcNow();
        var source = new MountSource
        {
            Mount = mount,
            Type = request.Type.Trim().ToLowerInvariant(),
            Name = request.Name.Trim(),
            Description = Trim(request.Description, 2000),
            CharacterId = request.CharacterId,
            DropRate = request.DropRate,
            DropRateType = request.DropRateType?.Trim().ToLowerInvariant(),
            ResetFrequency = request.ResetFrequency?.Trim().ToLowerInvariant(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        foreach (var requirement in request.Requirements ?? []) source.Requirements.Add(new MountRequirement { Kind = requirement.Kind.Trim().ToLowerInvariant(), Description = requirement.Description.Trim(), ReferenceId = requirement.ReferenceId, ReferenceValue = Trim(requirement.ReferenceValue, 500), IsSatisfied = requirement.IsSatisfied });
        _context.MountSources.Add(source);
        await _context.SaveChangesAsync(cancellationToken);
        return ToSourceResponse(source);
    }

    public async Task<MountResponse?> SetOwnershipAsync(Guid ownerUserId, Guid mountId, MountOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Source is not ("manual" or "addon" or "blizzard")) return null;
        if (request.CharacterId.HasValue && !await OwnsCharacterAsync(ownerUserId, request.CharacterId.Value, cancellationToken)) return null;
        var mount = await Query().FirstOrDefaultAsync(candidate => candidate.Id == mountId, cancellationToken);
        if (mount == null) return null;
        var ownership = await _context.MountOwnerships.FirstOrDefaultAsync(candidate => candidate.OwnerUserId == ownerUserId && candidate.MountId == mountId && candidate.CharacterId == request.CharacterId && candidate.Source == request.Source, cancellationToken);
        var now = UtcNow();
        if (ownership == null) _context.MountOwnerships.Add(ownership = new MountOwnership { OwnerUserId = ownerUserId, Mount = mount, CharacterId = request.CharacterId, Source = request.Source });
        ownership.IsOwned = request.IsOwned;
        ownership.ObservedAt = now;
        ownership.ExpiresAt = now.AddDays(30);
        ownership.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        return await GetAsync(ownerUserId, mount.Id, cancellationToken);
    }

    public async Task<MountAttemptResponse?> AddAttemptAsync(Guid ownerUserId, Guid sourceId, MountAttemptRequest request, CancellationToken cancellationToken = default)
    {
        if (request.CharacterId.HasValue && !await OwnsCharacterAsync(ownerUserId, request.CharacterId.Value, cancellationToken)) return null;
        var source = await _context.MountSources.FirstOrDefaultAsync(candidate => candidate.Id == sourceId, cancellationToken);
        if (source == null) return null;
        var attempt = new Attempt { OwnerUserId = ownerUserId, MountSourceId = sourceId, CharacterId = request.CharacterId, AttemptedAt = request.AttemptedAt?.ToUniversalTime() ?? UtcNow(), Source = request.Source is "addon" ? "addon" : "manual", Note = Trim(request.Note, 1000), CreatedAt = UtcNow() };
        _context.Attempts.Add(attempt);
        await _context.SaveChangesAsync(cancellationToken);
        return new MountAttemptResponse(attempt.Id, attempt.MountSourceId, attempt.CharacterId, attempt.AttemptedAt, attempt.Source, attempt.Note);
    }

    public async Task<int> ApplyCollectionAsync(Guid ownerUserId, IReadOnlySet<string> externalIds, CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        var existing = await _context.MountCollectionRecords
            .Where(record => record.OwnerUserId == ownerUserId)
            .ToListAsync(cancellationToken);
        foreach (var record in existing)
        {
            record.IsOwned = externalIds.Contains(record.ExternalId);
            record.ObservedAt = now;
            record.ExpiresAt = now.AddDays(30);
        }
        foreach (var externalId in externalIds.Where(id => existing.All(record => record.ExternalId != id)))
        {
            _context.MountCollectionRecords.Add(new MountCollectionRecord
            {
                OwnerUserId = ownerUserId,
                ExternalId = externalId,
                IsOwned = true,
                ObservedAt = now,
                ExpiresAt = now.AddDays(30),
            });
        }

        var followedMounts = await Query()
            .Where(mount => mount.Ownerships.Any(ownership => ownership.OwnerUserId == ownerUserId))
            .ToListAsync(cancellationToken);
        var updated = 0;
        foreach (var mount in followedMounts)
        {
            var externalId = mount.ExternalId.StartsWith("catalog:", StringComparison.Ordinal)
                ? mount.ExternalId[(mount.ExternalId.LastIndexOf(':') + 1)..]
                : mount.ExternalId;
            if (!externalIds.Contains(externalId)) continue;
            await MarkOwnedFromCollectionAsync(ownerUserId, mount, cancellationToken);
            updated++;
        }
        await _context.SaveChangesAsync(cancellationToken);
        return updated;
    }

    private IQueryable<Mount> Query() => _context.Mounts.Include(mount => mount.Sources).ThenInclude(source => source.Requirements).Include(mount => mount.Sources).ThenInclude(source => source.Attempts).Include(mount => mount.Ownerships);

    private async Task<bool> OwnsCharacterAsync(Guid ownerUserId, Guid characterId, CancellationToken cancellationToken) => await _context.Characters.AnyAsync(character => character.Id == characterId && character.OwnerUserId == ownerUserId, cancellationToken);

    private MountResponse ToResponse(Mount mount, Guid ownerUserId, IReadOnlySet<string>? collectedIds = null)
    {
        var ownership = mount.Ownerships.Where(candidate => candidate.OwnerUserId == ownerUserId && candidate.IsOwned && candidate.ExpiresAt > UtcNow()).ToList();
        var lastAttempt = mount.Sources.SelectMany(source => source.Attempts.Where(attempt => attempt.OwnerUserId == ownerUserId)).OrderByDescending(attempt => attempt.AttemptedAt).FirstOrDefault();
        var rates = mount.Sources.Where(source => source.DropRate is > 0 and <= 1).Select(source => source.DropRate!.Value).ToArray();
        double? cumulative = rates.Length == 0 ? null : 1 - rates.Aggregate(1d, (value, rate) => value * (1 - rate));
        var followed = mount.Ownerships.Any(candidate => candidate.OwnerUserId == ownerUserId);
        var catalogExternalId = mount.ExternalId.StartsWith("catalog:", StringComparison.Ordinal)
            ? mount.ExternalId[(mount.ExternalId.LastIndexOf(':') + 1)..]
            : mount.ExternalId;
        var isOwned = ownership.Count > 0 || collectedIds?.Contains(catalogExternalId) == true;
        return new MountResponse(mount.Id, mount.ExternalId, mount.Name, mount.Description, mount.IconUrl, mount.IsAvailable, followed, isOwned, isOwned, mount.Sources.Select(ToSourceResponse).ToArray(), lastAttempt?.AttemptedAt, cumulative);
    }

    private async Task EnsureFarmActivityAsync(Guid ownerUserId, Mount mount, bool markComplete, CancellationToken cancellationToken)
    {
        // Older followed mounts may predate source materialization. Do not make a
        // refresh fail just because the local row has no source yet.
        var source = mount.Sources.FirstOrDefault();
        if (source == null)
        {
            source = new MountSource
            {
                Mount = mount,
                Type = "rare",
                Name = $"Official details for {mount.Name}",
                Description = mount.Description,
                IsAvailable = mount.IsAvailable,
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            };
            mount.Sources.Add(source);
        }
        var existingActivity = await _context.Activities
            .Include(activity => activity.Completions)
            .Include(activity => activity.GoalStep)
            .ThenInclude(step => step.Goal)
            .FirstOrDefaultAsync(activity =>
            activity.GoalStep.Goal.OwnerUserId == ownerUserId
            && activity.SourceType == "mount"
            && activity.SourceId == mount.Id.ToString(), cancellationToken);
        if (existingActivity != null)
        {
            if (markComplete && !existingActivity.Completions.Any(completion => completion.UndoneAt == null && completion.Action == "got_it"))
                existingActivity.Completions.Add(CreateOwnershipCompletion(ownerUserId));
            return;
        }
        var now = UtcNow();
        var goal = new Goal
        {
            OwnerUserId = ownerUserId,
            Name = $"Farm {mount.Name}",
            Description = mount.Description,
            ScopeType = "character_group",
            Priority = 2,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var step = new GoalStep
        {
            Goal = goal,
            Name = source.Name,
            Description = source.Description,
            SortOrder = 0,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var activity = new Activity
        {
            GoalStep = step,
            Name = $"Farm {mount.Name}",
            Description = source.Name,
            Priority = 2,
            SourceType = "mount",
            SourceId = mount.Id.ToString(),
            ResetFrequency = source.ResetFrequency,
            CreatedAt = now,
            UpdatedAt = now,
        };
        if (markComplete) activity.Completions.Add(CreateOwnershipCompletion(ownerUserId));
        step.Activities.Add(activity);
        goal.Steps.Add(step);
        _context.Goals.Add(goal);
    }

    private ActivityCompletion CreateOwnershipCompletion(Guid ownerUserId) => new()
    {
        OwnerUserId = ownerUserId,
        Action = "got_it",
        Note = "Confirmed by Battle.net mount collection.",
        CompletedAt = UtcNow(),
    };

    private async Task MarkOwnedFromCollectionAsync(Guid ownerUserId, Mount mount, CancellationToken cancellationToken)
    {
        if (!await _context.MountOwnerships.AnyAsync(ownership =>
            ownership.OwnerUserId == ownerUserId && ownership.MountId == mount.Id && ownership.Source == "blizzard",
            cancellationToken))
        {
            _context.MountOwnerships.Add(new MountOwnership
            {
                Mount = mount,
                OwnerUserId = ownerUserId,
                Source = "blizzard",
                IsOwned = true,
                ObservedAt = UtcNow(),
                ExpiresAt = UtcNow().AddDays(30),
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            });
        }
        var activity = await _context.Activities.Include(candidate => candidate.Completions)
            .Include(candidate => candidate.GoalStep)
            .ThenInclude(step => step.Goal)
            .FirstOrDefaultAsync(candidate => candidate.GoalStep.Goal.OwnerUserId == ownerUserId
                && candidate.SourceType == "mount" && candidate.SourceId == mount.Id.ToString(), cancellationToken);
        if (activity != null && !activity.Completions.Any(completion => completion.UndoneAt == null && completion.Action == "got_it"))
        {
            activity.Completions.Add(new ActivityCompletion
            {
                OwnerUserId = ownerUserId,
                Action = "got_it",
                Note = "Confirmed by Battle.net mount collection.",
                CompletedAt = UtcNow(),
            });
        }
    }

    private static (string Type, string? Name) ReadOfficialSource(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var sourceType = root.TryGetProperty("source", out var source)
                && source.TryGetProperty("type", out var type) ? type.GetString() : null;
            var sourceName = source.ValueKind == JsonValueKind.Object
                && source.TryGetProperty("name", out var name) ? name.GetString() : null;
            return (sourceType?.ToLowerInvariant() switch
            {
                "drop" => "boss",
                "vendor" => "vendor",
                "quest" => "quest",
                "achievement" => "achievement",
                "profession" => "profession",
                "world_event" => "event",
                _ => "unknown",
            }, sourceName);
        }
        catch (JsonException)
        {
            return ("rare", null);
        }
    }

    private void UpdateFromCatalog(Mount mount, Domain.Entities.Catalog.CatalogEntry catalog)
    {
        mount.Name = catalog.Name;
        mount.Description = catalog.Description;
        mount.IconUrl = catalog.LocalImageStorageKey == null ? null : $"/api/catalog/{catalog.Id}/image";
        mount.IsAvailable = catalog.IsAvailable;
        mount.UpdatedAt = UtcNow();
        var (sourceType, sourceName) = ReadOfficialSource(catalog.PayloadJson);
        var source = mount.Sources.FirstOrDefault(candidate => candidate.ExternalId == $"blizzard:{catalog.ExternalId}");
        if (source == null)
        {
            source = new MountSource
            {
                MountId = mount.Id,
                ExternalId = $"blizzard:{catalog.ExternalId}",
                CreatedAt = UtcNow(),
                UpdatedAt = UtcNow(),
            };
            _context.MountSources.Add(source);
        }
        source.Type = SourceTypes.Contains(sourceType) ? sourceType : "rare";
        source.Name = Trim(sourceName, 300) ?? "Official Blizzard source details unavailable";
        source.Description = Trim(catalog.Description, 2000);
        source.LicenseOrPolicy = Trim(catalog.LicenseOrPolicy, 200);
        source.IsAvailable = catalog.IsAvailable;
        source.ResetFrequency = source.Type == "boss" ? "weekly" : null;
        source.UpdatedAt = UtcNow();
    }

    private MountSourceResponse ToSourceResponse(MountSource source) => new(source.Id, source.Type, source.Name, source.Description, source.CharacterId, source.DropRate, source.DropRateType, source.NextResetAt, source.IsAvailable, source.Requirements.Select(requirement => new MountRequirementResponse(requirement.Kind, requirement.Description, requirement.IsSatisfied)).ToArray(), source.Attempts.Count);
    private async Task SaveChangesWithRetryAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException exception) when (attempt < 2 && IsBusy(exception))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * (attempt + 1)), cancellationToken);
            }
        }
    }

    private static bool IsBusy(DbUpdateException exception) => exception.InnerException is SqliteException { SqliteErrorCode: 5 or 6 };
    private static string? SafeUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
    private static string? Trim(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, max)];
    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
}
