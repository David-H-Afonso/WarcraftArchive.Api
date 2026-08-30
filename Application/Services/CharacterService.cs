using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Entities.Appearance;
using WarcraftArchive.Api.Domain.Entities.Hubs;
using WarcraftArchive.Api.Domain.Entities.Reputation;
using WarcraftArchive.Api.Domain.Entities.Mounts;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Application.Services;

public class CharacterService : ICharacterService
{
    private readonly AppDbContext _context;
    private readonly IMediaStorage? _mediaStorage;
    public CharacterService(AppDbContext context, IMediaStorage? mediaStorage = null) { _context = context; _mediaStorage = mediaStorage; }

    public async Task<List<CharacterDto>> GetAllAsync(Guid ownerUserId)
    {
        return await _context.Characters
            .Include(c => c.OwnerUser)
            .Include(c => c.Warband)
            .Include(c => c.ExternalIdentity)
                .ThenInclude(identity => identity!.WowAccount)
            .Where(c => c.OwnerUserId == ownerUserId)
            .OrderBy(c => c.Name)
            .Select(c => ToDto(c))
            .ToListAsync();
    }

    public async Task<CharacterDto?> GetByIdAsync(Guid id, Guid ownerUserId)
    {
        var c = await _context.Characters
            .Include(c => c.OwnerUser)
            .Include(c => c.Warband)
            .Include(c => c.ExternalIdentity)
                .ThenInclude(identity => identity!.WowAccount)
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == ownerUserId);
        return c == null ? null : ToDto(c);
    }

    public async Task<CharacterImageDescriptor?> GetImageAsync(Guid id, Guid ownerUserId)
    {
        if (_mediaStorage == null) return null;
        var character = await _context.Characters.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.OwnerUserId == ownerUserId);
        if (character?.ImageStorageKey == null || character.ImageContentType == null || character.ImageHash == null || character.ImageFetchedAt == null) return null;
        var path = _mediaStorage.ResolvePath(character.ImageStorageKey);
        return File.Exists(path) ? new CharacterImageDescriptor(path, character.ImageContentType, character.ImageHash, character.ImageFetchedAt.Value) : null;
    }

    public async Task<CharacterDto?> CreateAsync(Guid ownerUserId, CreateCharacterRequest request)
    {
        if (request.WarbandId.HasValue && !await _context.Warbands
                .AnyAsync(w => w.Id == request.WarbandId.Value && w.OwnerUserId == ownerUserId))
            return null;

        var character = new Character
        {
            Name = request.Name.Trim(),
            Level = request.Level,
            Class = request.Class.Trim(),
            Race = request.Race?.Trim(),
            Covenant = request.Covenant?.Trim(),
            WarbandId = request.WarbandId,
            OwnerUserId = ownerUserId,
        };
        _context.Characters.Add(character);
        await _context.SaveChangesAsync();
        await _context.Entry(character).Reference(c => c.OwnerUser).LoadAsync();
        await _context.Entry(character).Reference(c => c.Warband).LoadAsync();
        return ToDto(character);
    }

    public async Task<CharacterDto?> UpdateAsync(Guid id, Guid ownerUserId, UpdateCharacterRequest request)
    {
        var character = await _context.Characters
            .Include(c => c.OwnerUser)
            .Include(c => c.Warband)
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == ownerUserId);
        if (character == null) return null;

        if (request.WarbandId.HasValue && !await _context.Warbands
                .AnyAsync(w => w.Id == request.WarbandId.Value && w.OwnerUserId == ownerUserId))
            return null;

        character.Name = request.Name.Trim();
        character.Level = request.Level;
        character.Class = request.Class.Trim();
        character.Race = request.Race?.Trim();
        character.Covenant = request.Covenant?.Trim();
        character.WarbandId = request.WarbandId;
        await _context.SaveChangesAsync();
        await _context.Entry(character).Reference(c => c.OwnerUser).LoadAsync();
        await _context.Entry(character).Reference(c => c.Warband).LoadAsync();
        return ToDto(character);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid ownerUserId)
    {
        var character = await _context.Characters
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerUserId == ownerUserId);
        if (character == null) return false;
        _context.Characters.Remove(character);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<CharacterMergeResponse?> MergeAsync(Guid ownerUserId, MergeCharactersRequest request, CancellationToken cancellationToken = default)
    {
        if (request.SourceCharacterId == request.TargetCharacterId) return null;
        var source = await _context.Characters.FirstOrDefaultAsync(character => character.Id == request.SourceCharacterId && character.OwnerUserId == ownerUserId, cancellationToken);
        var target = await _context.Characters.FirstOrDefaultAsync(character => character.Id == request.TargetCharacterId && character.OwnerUserId == ownerUserId, cancellationToken);
        if (source == null || target == null) return null;

        var sourceTrackings = await _context.Trackings.Where(tracking => tracking.CharacterId == source.Id).ToListAsync(cancellationToken);
        var targetTrackingKeys = await _context.Trackings.Where(tracking => tracking.CharacterId == target.Id).Select(tracking => new { tracking.ContentId, tracking.Difficulty }).ToListAsync(cancellationToken);
        if (sourceTrackings.Any(sourceTracking => targetTrackingKeys.Any(targetKey => targetKey.ContentId == sourceTracking.ContentId && targetKey.Difficulty == sourceTracking.Difficulty))) return null;

        var sourceHubs = await _context.CharacterHubs.Where(hub => hub.CharacterId == source.Id).ToListAsync(cancellationToken);
        var targetHubTypes = await _context.CharacterHubs.Where(hub => hub.CharacterId == target.Id).Select(hub => hub.HubType).ToListAsync(cancellationToken);
        if (sourceHubs.Any(hub => targetHubTypes.Contains(hub.HubType))) return null;

        var sourceMountOwnerships = await _context.MountOwnerships.Where(ownership => ownership.CharacterId == source.Id).ToListAsync(cancellationToken);
        var targetMountOwnerships = await _context.MountOwnerships.Where(ownership => ownership.CharacterId == target.Id).ToListAsync(cancellationToken);
        if (sourceMountOwnerships.Any(ownership => targetMountOwnerships.Any(candidate => candidate.MountId == ownership.MountId && candidate.Source == ownership.Source)))
            return null;

        var sourceAppearanceOwnerships = await _context.AppearanceOwnerships.Where(ownership => ownership.CharacterId == source.Id).ToListAsync(cancellationToken);
        var targetAppearanceOwnerships = await _context.AppearanceOwnerships.Where(ownership => ownership.CharacterId == target.Id).ToListAsync(cancellationToken);
        if (sourceAppearanceOwnerships.Any(ownership => targetAppearanceOwnerships.Any(candidate => candidate.AppearanceId == ownership.AppearanceId && candidate.Source == ownership.Source)))
            return null;

        var sourceReputationTracks = await _context.ReputationTracks.Where(track => track.CharacterId == source.Id).ToListAsync(cancellationToken);
        var targetReputationTracks = await _context.ReputationTracks.Where(track => track.CharacterId == target.Id).Select(track => new { track.FactionId, track.ScopeType }).ToListAsync(cancellationToken);
        if (sourceReputationTracks.Any(track => targetReputationTracks.Any(candidate => candidate.FactionId == track.FactionId && candidate.ScopeType == track.ScopeType)))
            return null;

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var tracking in sourceTrackings) tracking.CharacterId = target.Id;
        foreach (var hub in sourceHubs) hub.CharacterId = target.Id;

        var sourceActivities = await _context.Activities.Where(activity => activity.CharacterId == source.Id).ToListAsync(cancellationToken);
        foreach (var activity in sourceActivities) activity.CharacterId = target.Id;

        var goals = await _context.Goals.Where(goal => goal.PreferredCharacterId == source.Id).ToListAsync(cancellationToken);
        foreach (var goal in goals) goal.PreferredCharacterId = target.Id;

        var mountSources = await _context.MountSources.Where(sourceEntry => sourceEntry.CharacterId == source.Id).ToListAsync(cancellationToken);
        foreach (var mountSource in mountSources) mountSource.CharacterId = target.Id;
        var attempts = await _context.Attempts.Where(attempt => attempt.CharacterId == source.Id).ToListAsync(cancellationToken);
        foreach (var attempt in attempts) attempt.CharacterId = target.Id;

        foreach (var ownership in sourceMountOwnerships)
        {
            var duplicate = targetMountOwnerships.FirstOrDefault(candidate => candidate.MountId == ownership.MountId && candidate.Source == ownership.Source);
            if (duplicate == null) ownership.CharacterId = target.Id;
            else
            {
                duplicate.IsOwned |= ownership.IsOwned;
                _context.MountOwnerships.Remove(ownership);
            }
        }

        foreach (var ownership in sourceAppearanceOwnerships)
        {
            var duplicate = targetAppearanceOwnerships.FirstOrDefault(candidate => candidate.AppearanceId == ownership.AppearanceId && candidate.Source == ownership.Source);
            if (duplicate == null) ownership.CharacterId = target.Id;
            else
            {
                duplicate.IsCollected |= ownership.IsCollected;
                duplicate.IsUsable |= ownership.IsUsable;
                _context.AppearanceOwnerships.Remove(ownership);
            }
        }

        foreach (var track in sourceReputationTracks)
        {
            track.CharacterId = target.Id;
        }

        var sourceIdentity = await _context.ExternalIdentities.FirstOrDefaultAsync(identity => identity.CharacterId == source.Id, cancellationToken);
        var targetIdentity = await _context.ExternalIdentities.FirstOrDefaultAsync(identity => identity.CharacterId == target.Id, cancellationToken);
        if (sourceIdentity != null)
        {
            // Keep the selected target identity. If both rows are external, the
            // source identity is detached rather than silently reassigned.
            if (targetIdentity == null) sourceIdentity.CharacterId = target.Id;
            else
            {
                sourceIdentity.CharacterId = null;
                sourceIdentity.Status = "merged";
            }
        }

        if (target.ImageStorageKey == null && source.ImageStorageKey != null)
        {
            target.ImageStorageKey = source.ImageStorageKey;
            target.ImageContentType = source.ImageContentType;
            target.ImageHash = source.ImageHash;
            target.ImageFetchedAt = source.ImageFetchedAt;
            target.ImageSource = source.ImageSource;
        }

        var referencesMoved = sourceTrackings.Count + sourceActivities.Count + goals.Count + sourceHubs.Count + mountSources.Count + attempts.Count + sourceMountOwnerships.Count + sourceAppearanceOwnerships.Count + sourceReputationTracks.Count;
        _context.Characters.Remove(source);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CharacterMergeResponse(target.Id, source.Id, sourceTrackings.Count, sourceActivities.Count, referencesMoved);
    }

    private static CharacterDto ToDto(Character c)
    {
        var warband = c.Warband?.OwnerUserId == c.OwnerUserId ? c.Warband : null;
        return new CharacterDto(
            c.Id, c.Name, c.Level, c.Class, c.Race, c.Covenant,
            warband?.Id, warband?.Name, warband?.Color,
            c.OwnerUserId, c.OwnerUser?.UserName,
            c.ImageStorageKey == null ? null : $"/characters/{c.Id}/image", c.ImageSource,
            c.ExternalIdentity?.RealmSlug,
            c.ExternalIdentity?.WowAccount?.ExternalId,
            c.IsExternal,
            c.CreatedAt, c.UpdatedAt);
    }
}
