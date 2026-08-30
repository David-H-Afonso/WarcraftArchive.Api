using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Reputation;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class ReputationService : IReputationService
{
    private static readonly HashSet<string> ProgressTypes = ["classic", "friendship", "renown", "paragon"];
    private static readonly HashSet<string> ScopeTypes = ["character", "character_group"];
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public ReputationService(AppDbContext context, TimeProvider timeProvider) { _context = context; _timeProvider = timeProvider; }

    public async Task<IReadOnlyList<ReputationTrackResponse>> GetAllAsync(Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        var tracks = await Query(ownerUserId).OrderBy(track => track.Faction.Name).ThenBy(track => track.Name).ToListAsync(cancellationToken);
        return tracks.Select(ToResponse).ToArray();
    }

    public async Task<FactionResponse?> CreateFactionAsync(Guid ownerUserId, CreateFactionRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ExternalId) || string.IsNullOrWhiteSpace(request.Name)) return null;
        var faction = new Faction { ExternalId = request.ExternalId.Trim(), Name = request.Name.Trim(), IconUrl = SafeUrl(request.IconUrl), Locale = request.Locale is "es_ES" or "en_GB" ? request.Locale : "es_ES", CreatedAt = UtcNow(), UpdatedAt = UtcNow() };
        _context.Factions.Add(faction);
        await _context.SaveChangesAsync(cancellationToken);
        return ToFactionResponse(faction);
    }

    public async Task<ReputationTrackResponse?> CreateTrackAsync(Guid ownerUserId, CreateReputationTrackRequest request, CancellationToken cancellationToken = default)
    {
        if (!ProgressTypes.Contains(request.ProgressType) || !ScopeTypes.Contains(request.ScopeType) || request.CurrentPoints < 0 || request.TargetPoints < request.CurrentPoints) return null;
        if (!await _context.Factions.AnyAsync(faction => faction.Id == request.FactionId, cancellationToken)) return null;
        if (request.CharacterId.HasValue && !await OwnsCharacterAsync(ownerUserId, request.CharacterId.Value, cancellationToken)) return null;
        var track = new ReputationTrack { OwnerUserId = ownerUserId, FactionId = request.FactionId, Name = request.Name.Trim(), ProgressType = request.ProgressType, ScopeType = request.ScopeType, CharacterId = request.CharacterId, CurrentPoints = request.CurrentPoints, TargetPoints = request.TargetPoints, CurrentLevel = request.CurrentLevel, TargetLevel = request.TargetLevel, ParagonThreshold = request.ParagonThreshold, UpdatedAt = UtcNow() };
        _context.ReputationTracks.Add(track);
        await _context.SaveChangesAsync(cancellationToken);
        return await GetAsync(ownerUserId, track.Id, cancellationToken);
    }

    public async Task<ReputationTrackResponse?> UpdateProgressAsync(Guid ownerUserId, Guid trackId, ReputationProgressRequest request, CancellationToken cancellationToken = default)
    {
        var track = await _context.ReputationTracks.FirstOrDefaultAsync(candidate => candidate.Id == trackId && candidate.OwnerUserId == ownerUserId, cancellationToken);
        if (track == null || request.CurrentPoints < 0 || request.CurrentPoints > track.TargetPoints || request.CurrentLevel < 0) return null;
        track.CurrentPoints = request.CurrentPoints; track.CurrentLevel = request.CurrentLevel; track.UpdatedAt = UtcNow();
        _context.ReputationProgress.Add(new ReputationProgress { ReputationTrackId = track.Id, OwnerUserId = ownerUserId, CurrentPoints = request.CurrentPoints, CurrentLevel = request.CurrentLevel, Source = request.Source is "addon" or "blizzard" ? request.Source : "manual", ObservedAt = UtcNow(), Note = Trim(request.Note, 1000) });
        await _context.SaveChangesAsync(cancellationToken);
        return await GetAsync(ownerUserId, track.Id, cancellationToken);
    }

    public async Task<ReputationSourceResponse?> AddSourceAsync(Guid ownerUserId, Guid trackId, CreateReputationSourceRequest request, CancellationToken cancellationToken = default)
    {
        var track = await _context.ReputationTracks.FirstOrDefaultAsync(candidate => candidate.Id == trackId && candidate.OwnerUserId == ownerUserId, cancellationToken);
        if (track == null || request.Points <= 0 || string.IsNullOrWhiteSpace(request.Name)) return null;
        var source = new ReputationSource { ReputationTrackId = trackId, Type = request.Type.Trim().ToLowerInvariant(), Name = request.Name.Trim(), Points = request.Points, LimitPerDay = request.LimitPerDay, LimitPerWeek = request.LimitPerWeek, MinimumLevel = request.MinimumLevel, NextResetAt = request.NextResetAt?.ToUniversalTime() };
        _context.ReputationSources.Add(source); await _context.SaveChangesAsync(cancellationToken); return ToSourceResponse(source);
    }

    public async Task<ReputationRewardResponse?> AddRewardAsync(Guid ownerUserId, Guid trackId, CreateReputationRewardRequest request, CancellationToken cancellationToken = default)
    {
        if (request.RequiredLevel < 0 || string.IsNullOrWhiteSpace(request.Name)) return null;
        var track = await _context.ReputationTracks.FirstOrDefaultAsync(candidate => candidate.Id == trackId && candidate.OwnerUserId == ownerUserId, cancellationToken);
        if (track == null) return null;
        var reward = new ReputationReward { ReputationTrackId = trackId, RewardType = request.RewardType.Trim().ToLowerInvariant(), Name = request.Name.Trim(), RequiredLevel = request.RequiredLevel, ReferenceId = request.ReferenceId };
        _context.ReputationRewards.Add(reward); await _context.SaveChangesAsync(cancellationToken); return ToRewardResponse(reward);
    }

    private async Task<ReputationTrackResponse?> GetAsync(Guid ownerUserId, Guid id, CancellationToken cancellationToken) => (await Query(ownerUserId).FirstOrDefaultAsync(track => track.Id == id, cancellationToken)) is { } track ? ToResponse(track) : null;
    private IQueryable<ReputationTrack> Query(Guid ownerUserId) => _context.ReputationTracks.Include(track => track.Faction).Include(track => track.Sources).Include(track => track.Rewards).Where(track => track.OwnerUserId == ownerUserId);
    private ReputationTrackResponse ToResponse(ReputationTrack track) { var remaining = Math.Max(0, track.TargetPoints - track.CurrentPoints); var ratio = track.TargetPoints == 0 ? 1d : Math.Clamp((double)track.CurrentPoints / track.TargetPoints, 0, 1); var next = track.CurrentLevel < track.TargetLevel ? $"Reach level {track.CurrentLevel + 1}" : remaining > 0 ? $"Earn {remaining} points" : "All milestones reached"; return new(track.Id, ToFactionResponse(track.Faction), track.Name, track.ProgressType, track.ScopeType, track.CharacterId, track.CurrentPoints, track.TargetPoints, remaining, track.CurrentLevel, track.TargetLevel, track.ParagonThreshold, ratio, next, track.Sources.Select(ToSourceResponse).ToArray(), track.Rewards.Select(ToRewardResponse).ToArray()); }
    private static FactionResponse ToFactionResponse(Faction faction) => new(faction.Id, faction.ExternalId, faction.Name, faction.IconUrl, faction.Locale);
    private static ReputationSourceResponse ToSourceResponse(ReputationSource source) => new(source.Id, source.Type, source.Name, source.Points, source.LimitPerDay, source.LimitPerWeek, source.MinimumLevel, source.NextResetAt, source.IsAvailable);
    private static ReputationRewardResponse ToRewardResponse(ReputationReward reward) => new(reward.Id, reward.RewardType, reward.Name, reward.RequiredLevel, reward.ReferenceId, reward.IsClaimed);
    private async Task<bool> OwnsCharacterAsync(Guid userId, Guid id, CancellationToken token) => await _context.Characters.AnyAsync(character => character.Id == id && character.OwnerUserId == userId, token);
    private static string? SafeUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
    private static string? Trim(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(max, value.Trim().Length)];
    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
}
