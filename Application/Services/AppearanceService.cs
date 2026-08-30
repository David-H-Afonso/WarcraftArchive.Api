using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Appearance;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class AppearanceService : IAppearanceService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    public AppearanceService(AppDbContext context, TimeProvider timeProvider) { _context = context; _timeProvider = timeProvider; }

    public async Task<IReadOnlyList<AppearanceSetResponse>> GetSetsAsync(Guid ownerUserId, string? expansion = null, string? className = null, CancellationToken cancellationToken = default)
    {
        var query = Query();
        if (!string.IsNullOrWhiteSpace(expansion)) query = query.Where(set => set.Expansion == expansion.Trim());
        if (!string.IsNullOrWhiteSpace(className)) query = query.Where(set => set.ClassRestriction == null || set.ClassRestriction == className.Trim());
        var sets = await query.OrderBy(set => set.Name).ToListAsync(cancellationToken);
        return sets.Select(set => ToResponse(set, ownerUserId)).ToArray();
    }

    public async Task<AppearanceSetResponse?> GetSetAsync(Guid ownerUserId, Guid setId, CancellationToken cancellationToken = default) => (await Query().FirstOrDefaultAsync(set => set.Id == setId, cancellationToken)) is { } set ? ToResponse(set, ownerUserId) : null;

    public async Task<AppearanceSetResponse?> CreateSetAsync(Guid ownerUserId, CreateAppearanceSetRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ExternalId) || string.IsNullOrWhiteSpace(request.Name)) return null;
        if (await _context.AppearanceSets.AnyAsync(set => set.ExternalId == request.ExternalId.Trim(), cancellationToken)) return null;
        var now = UtcNow();
        var set = new AppearanceSet { ExternalId = request.ExternalId.Trim(), Name = request.Name.Trim(), Expansion = Trim(request.Expansion, 100), ClassRestriction = Trim(request.ClassRestriction, 100), CreatedAt = now, UpdatedAt = now };
        _context.AppearanceSets.Add(set); await _context.SaveChangesAsync(cancellationToken); return ToResponse(set, ownerUserId);
    }

    public async Task<AppearanceResponse?> AddAppearanceAsync(Guid ownerUserId, Guid setId, CreateAppearanceRequest request, CancellationToken cancellationToken = default)
    {
        var set = await Query().FirstOrDefaultAsync(candidate => candidate.Id == setId, cancellationToken);
        if (set == null || string.IsNullOrWhiteSpace(request.ExternalId) || string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Slot)) return null;
        var appearance = new Appearance { AppearanceSet = set, ExternalId = request.ExternalId.Trim(), Name = request.Name.Trim(), Slot = request.Slot.Trim().ToLowerInvariant(), ArmorOrWeaponType = Trim(request.ArmorOrWeaponType, 100), ClassRestriction = Trim(request.ClassRestriction, 100), SpecRestriction = Trim(request.SpecRestriction, 100), RaceRestriction = Trim(request.RaceRestriction, 100), IconUrl = SafeUrl(request.IconUrl), CreatedAt = UtcNow(), UpdatedAt = UtcNow() };
        _context.Appearances.Add(appearance); await _context.SaveChangesAsync(cancellationToken); return ToAppearanceResponse(appearance, ownerUserId);
    }

    public async Task<AppearanceSourceResponse?> AddSourceAsync(Guid ownerUserId, Guid appearanceId, CreateAppearanceSourceRequest request, CancellationToken cancellationToken = default)
    {
        var appearance = await _context.Appearances.FirstOrDefaultAsync(candidate => candidate.Id == appearanceId, cancellationToken);
        if (appearance == null || string.IsNullOrWhiteSpace(request.SourceType) || string.IsNullOrWhiteSpace(request.Name)) return null;
        var source = new AppearanceSource { AppearanceId = appearanceId, SourceType = request.SourceType.Trim().ToLowerInvariant(), Name = request.Name.Trim(), ItemExternalId = Trim(request.ItemExternalId, 200), Difficulty = Trim(request.Difficulty, 50), BossName = Trim(request.BossName, 200), MountSourceId = request.MountSourceId, CreatedAt = UtcNow() };
        _context.AppearanceSources.Add(source); await _context.SaveChangesAsync(cancellationToken); return ToSourceResponse(source);
    }

    public async Task<AppearanceSetResponse?> SetOwnershipAsync(Guid ownerUserId, Guid appearanceId, AppearanceOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Source is not ("manual" or "addon" or "blizzard")) return null;
        if (request.CharacterId.HasValue && !await _context.Characters.AnyAsync(character => character.Id == request.CharacterId && character.OwnerUserId == ownerUserId, cancellationToken)) return null;
        var appearance = await _context.Appearances.FirstOrDefaultAsync(candidate => candidate.Id == appearanceId, cancellationToken);
        if (appearance == null) return null;
        var ownership = await _context.AppearanceOwnerships.FirstOrDefaultAsync(candidate => candidate.OwnerUserId == ownerUserId && candidate.AppearanceId == appearanceId && candidate.CharacterId == request.CharacterId && candidate.Source == request.Source, cancellationToken);
        if (ownership == null) _context.AppearanceOwnerships.Add(ownership = new AppearanceOwnership { OwnerUserId = ownerUserId, AppearanceId = appearanceId, CharacterId = request.CharacterId, Source = request.Source });
        ownership.IsCollected = request.IsCollected; ownership.IsUsable = request.IsUsable && request.IsCollected; ownership.ObservedAt = UtcNow(); ownership.ExpiresAt = UtcNow().AddDays(30);
        await _context.SaveChangesAsync(cancellationToken);
        return await GetSetAsync(ownerUserId, appearance.AppearanceSetId, cancellationToken);
    }

    private IQueryable<AppearanceSet> Query() => _context.AppearanceSets.Include(set => set.Appearances).ThenInclude(appearance => appearance.Sources).Include(set => set.Appearances).ThenInclude(appearance => appearance.Ownerships);
    private AppearanceSetResponse ToResponse(AppearanceSet set, Guid ownerUserId) { var pieces = set.Appearances.Select(appearance => ToAppearanceResponse(appearance, ownerUserId)).OrderBy(appearance => appearance.Slot).ThenBy(appearance => appearance.Name).ToArray(); var collected = pieces.Count(piece => piece.IsCollected); var next = pieces.FirstOrDefault(piece => !piece.IsCollected)?.Sources.FirstOrDefault()?.Name; return new(set.Id, set.ExternalId, set.Name, set.Expansion, set.ClassRestriction, pieces.Length, collected, pieces.Length - collected, pieces.Length == 0 ? 0 : (double)collected / pieces.Length, pieces, next); }
    private AppearanceResponse ToAppearanceResponse(Appearance appearance, Guid ownerUserId) { var owned = appearance.Ownerships.Any(ownership => ownership.OwnerUserId == ownerUserId && ownership.IsCollected && ownership.ExpiresAt > UtcNow()); var usable = appearance.Ownerships.Any(ownership => ownership.OwnerUserId == ownerUserId && ownership.IsCollected && ownership.IsUsable && ownership.ExpiresAt > UtcNow()); return new(appearance.Id, appearance.ExternalId, appearance.Name, appearance.Slot, appearance.ArmorOrWeaponType, appearance.ClassRestriction, appearance.SpecRestriction, appearance.RaceRestriction, owned, usable, appearance.Sources.Select(ToSourceResponse).ToArray()); }
    private static AppearanceSourceResponse ToSourceResponse(AppearanceSource source) => new(source.Id, source.SourceType, source.Name, source.ItemExternalId, source.Difficulty, source.BossName);
    private static string? SafeUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
    private static string? Trim(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(max, value.Trim().Length)];
    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
}
