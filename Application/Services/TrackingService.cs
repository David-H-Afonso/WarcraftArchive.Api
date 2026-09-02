using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;

namespace WarcraftArchive.Api.Application.Services;

public class TrackingService : ITrackingService
{
    private static readonly HashSet<string> ValidActions = ["done", "attempt", "got_it", "skip"];
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    public TrackingService(AppDbContext context, TimeProvider? timeProvider = null)
    {
        _context = context;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<List<TrackingDto>> GetAllAsync(
        Guid ownerUserId, Guid? characterId, TrackingStatus? status, Frequency? frequency,
        string? expansion, Guid? motiveId, Guid? contentId)
    {
        await ReconcileDueStatesAsync(ownerUserId);
        var query = _context.Trackings
            .Include(t => t.Character)
            .Include(t => t.Content).ThenInclude(c => c.Motives)
            .AsQueryable();

        query = query.Where(t => t.Character.OwnerUserId == ownerUserId
                              && t.Content.OwnerUserId == ownerUserId);
        if (characterId.HasValue) query = query.Where(t => t.CharacterId == characterId.Value);
        if (status.HasValue) query = query.Where(t => t.Status == status.Value);
        if (frequency.HasValue) query = query.Where(t => t.Frequency == frequency.Value);
        if (contentId.HasValue) query = query.Where(t => t.ContentId == contentId.Value);
        if (!string.IsNullOrWhiteSpace(expansion))
        {
            var exp = expansion.Trim().ToLower();
            query = query.Where(t => t.Content.Expansion.ToLower().Contains(exp));
        }
        if (motiveId.HasValue)
            query = query.Where(t => t.Content.Motives.Any(m => m.Id == motiveId.Value
                && m.OwnerUserId == ownerUserId));

        var list = await query
            .OrderBy(t => t.Content.Expansion).ThenBy(t => t.Content.Name).ThenBy(t => t.Character.Name)
            .ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<TrackingDto?> GetByIdAsync(Guid id, Guid ownerUserId)
    {
        await ReconcileDueStatesAsync(ownerUserId);
        var t = await _context.Trackings
            .Include(t => t.Character)
            .Include(t => t.Content).ThenInclude(c => c.Motives)
            .FirstOrDefaultAsync(t => t.Id == id
                && t.Character.OwnerUserId == ownerUserId
                && t.Content.OwnerUserId == ownerUserId);
        return t == null ? null : ToDto(t);
    }

    public async Task<TodayResponse> GetTodayAsync(Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        await ReconcileDueStatesAsync(ownerUserId);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var trackings = await _context.Trackings
            .Include(tracking => tracking.Character)
            .Include(tracking => tracking.Content).ThenInclude(content => content.Motives)
            .Where(tracking => tracking.Character.OwnerUserId == ownerUserId
                && tracking.Content.OwnerUserId == ownerUserId
                && (tracking.Status == TrackingStatus.NotStarted
                    || tracking.Status == TrackingStatus.Pending
                    || tracking.Status == TrackingStatus.InProgress
                    || tracking.Status == TrackingStatus.LastWeek))
            .OrderBy(tracking => tracking.Status)
            .ThenBy(tracking => tracking.Content.Name)
            .ThenBy(tracking => tracking.Character.Name)
            .ToListAsync(cancellationToken);
        return new TodayResponse(trackings.Select(ToDto).ToArray(), now);
    }

    public async Task<(TrackingActionResponse? Response, string? Error)> ApplyActionAsync(
        Guid id,
        Guid ownerUserId,
        TrackingActionRequest request,
        CancellationToken cancellationToken = default)
    {
        var action = request.Action.Trim().ToLowerInvariant();
        if (!ValidActions.Contains(action)) return (null, "Unknown tracking action.");

        var tracking = await _context.Trackings
            .Include(candidate => candidate.Character)
            .Include(candidate => candidate.Content)
            .FirstOrDefaultAsync(candidate => candidate.Id == id
                && candidate.Character.OwnerUserId == ownerUserId
                && candidate.Content.OwnerUserId == ownerUserId, cancellationToken);
        if (tracking == null) return (null, null);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (action is "done" or "got_it" or "skip")
        {
            tracking.Status = TrackingStatus.Finished;
            tracking.LastCompletedAt = now;
        }
        else if (tracking.Status == TrackingStatus.NotStarted)
        {
            tracking.Status = TrackingStatus.InProgress;
        }

        await _context.SaveChangesAsync(cancellationToken);
        return (new TrackingActionResponse(id, action, tracking.Status, now), null);
    }

    public async Task<(TrackingDto? Dto, string? Error)> CreateAsync(Guid ownerUserId, CreateTrackingRequest request)
    {
        var character = await _context.Characters
            .FirstOrDefaultAsync(c => c.Id == request.CharacterId && c.OwnerUserId == ownerUserId);
        if (character == null) return (null, "Character not found.");
        var content = await _context.Contents
            .FirstOrDefaultAsync(c => c.Id == request.ContentId && c.OwnerUserId == ownerUserId);
        if (content == null) return (null, "Content not found.");
        // Difficulty is already a DifficultyFlags single-flag value
        if ((content.AllowedDifficulties & (int)request.Difficulty) == 0)
            return (null, $"Difficulty '{request.Difficulty}' is not allowed for this content. Allowed: {(DifficultyFlags)content.AllowedDifficulties}");
        var exists = await _context.Trackings.AnyAsync(t => t.CharacterId == request.CharacterId && t.ContentId == request.ContentId && t.Difficulty == request.Difficulty);
        if (exists) return (null, "A tracking entry for this character, content and difficulty already exists.");

        var tracking = new Tracking
        {
            CharacterId = request.CharacterId,
            ContentId = request.ContentId,
            Difficulty = request.Difficulty,
            Frequency = request.Frequency,
            Status = request.Status,
            Comment = request.Comment?.Trim(),
            LastCompletedAt = request.LastCompletedAt,
        };
        _context.Trackings.Add(tracking);
        await _context.SaveChangesAsync();
        await _context.Entry(tracking).Reference(t => t.Character).LoadAsync();
        await _context.Entry(tracking).Reference(t => t.Content).Query().Include(c => c.Motives).LoadAsync();
        return (ToDto(tracking), null);
    }

    public async Task<(TrackingDto? Dto, string? Error)> UpdateAsync(Guid id, Guid ownerUserId, UpdateTrackingRequest request)
    {
        var tracking = await _context.Trackings
            .Include(t => t.Character)
            .Include(t => t.Content).ThenInclude(c => c.Motives)
            .FirstOrDefaultAsync(t => t.Id == id
                && t.Character.OwnerUserId == ownerUserId
                && t.Content.OwnerUserId == ownerUserId);
        if (tracking == null) return (null, null);
        // Difficulty is already a DifficultyFlags single-flag value
        if ((tracking.Content.AllowedDifficulties & (int)request.Difficulty) == 0)
            return (null, $"Difficulty '{request.Difficulty}' is not allowed for this content. Allowed: {(DifficultyFlags)tracking.Content.AllowedDifficulties}");
        if (request.Difficulty != tracking.Difficulty)
        {
            var ex2 = await _context.Trackings.AnyAsync(t => t.CharacterId == tracking.CharacterId && t.ContentId == tracking.ContentId && t.Difficulty == request.Difficulty && t.Id != id);
            if (ex2) return (null, "A tracking entry for this character, content and difficulty already exists.");
        }
        tracking.Difficulty = request.Difficulty;
        tracking.Frequency = request.Frequency;
        tracking.Status = request.Status;
        tracking.Comment = request.Comment?.Trim();
        tracking.LastCompletedAt = request.LastCompletedAt;
        await _context.SaveChangesAsync();
        return (ToDto(tracking), null);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid ownerUserId)
    {
        var tracking = await _context.Trackings
            .Include(t => t.Character)
            .Include(t => t.Content)
            .FirstOrDefaultAsync(t => t.Id == id
                && t.Character.OwnerUserId == ownerUserId
                && t.Content.OwnerUserId == ownerUserId);
        if (tracking == null) return false;
        _context.Trackings.Remove(tracking);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<(HouseholdTrackingStatusDetail? Detail, string? Error)> UpdateHouseholdStatusAsync(
        Guid id,
        Guid ownerUserId,
        UpdateHouseholdTrackingStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var tracking = await _context.Trackings
            .Include(t => t.Character)
            .Include(t => t.Content)
            .FirstOrDefaultAsync(t => t.Id == id
                && t.Character.OwnerUserId == ownerUserId
                && t.Content.OwnerUserId == ownerUserId, cancellationToken);
        if (tracking is null)
            return (null, null);

        if (!Enum.IsDefined(request.Status))
            return (null, "Unknown tracking status.");

        var frequencyError = ValidateStatusFrequency(request.Status, tracking.Frequency);
        if (frequencyError is not null)
            return (null, frequencyError);

        if (!IsAllowedStatusTransition(tracking.Status, request.Status))
            return (null, $"Transition from {tracking.Status} to {request.Status} is not allowed.");

        if (tracking.Status != request.Status)
        {
            tracking.Status = request.Status;
            if (request.Status == TrackingStatus.Finished)
                tracking.LastCompletedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
        }

        return (ToHouseholdStatusDetail(tracking), null);
    }

    internal static TrackingDto ToDto(Tracking t) => new(
        t.Id,
        t.CharacterId, t.Character.Name, t.Character.Class, t.Character.Race,
        t.ContentId, t.Content.Name, t.Content.Expansion,
        t.Content.Comment,
        t.Difficulty, t.Frequency, t.Status,
        t.Comment, t.LastCompletedAt,
        t.CreatedAt, t.UpdatedAt);

    private static string? ValidateStatusFrequency(TrackingStatus status, Frequency frequency) => status switch
    {
        TrackingStatus.LastDay when frequency != Frequency.Daily =>
            "LastDay status is only valid for Daily trackings.",
        TrackingStatus.LastWeek when frequency != Frequency.Weekly =>
            "LastWeek status is only valid for Weekly trackings.",
        _ => null,
    };

    private static bool IsAllowedStatusTransition(TrackingStatus current, TrackingStatus next) =>
        current == next || current switch
        {
            TrackingStatus.NotStarted => next == TrackingStatus.Pending,
            TrackingStatus.Pending => next is TrackingStatus.NotStarted or TrackingStatus.InProgress,
            TrackingStatus.InProgress => next is TrackingStatus.Pending or TrackingStatus.Finished,
            TrackingStatus.Finished => next is TrackingStatus.NotStarted or TrackingStatus.InProgress
                or TrackingStatus.LastDay or TrackingStatus.LastWeek,
            TrackingStatus.LastDay => next is TrackingStatus.NotStarted or TrackingStatus.Finished,
            TrackingStatus.LastWeek => next is TrackingStatus.NotStarted or TrackingStatus.Finished,
            _ => false,
        };

    private static HouseholdTrackingStatusDetail ToHouseholdStatusDetail(Tracking tracking) => new(
        tracking.Id,
        tracking.CharacterId,
        tracking.Character.Name,
        tracking.Character.Class,
        tracking.Character.Race,
        tracking.ContentId,
        tracking.Content.Name,
        tracking.Content.Expansion,
        (int)tracking.Difficulty,
        tracking.Difficulty.ToString(),
        (int)tracking.Frequency,
        tracking.Frequency.ToString(),
        (int)tracking.Status,
        ToStatusLabel(tracking.Status),
        tracking.Comment,
        tracking.LastCompletedAt,
        tracking.UpdatedAt);

    private static string ToStatusLabel(TrackingStatus status) => status switch
    {
        TrackingStatus.NotStarted => "Not Started",
        TrackingStatus.InProgress => "In Progress",
        TrackingStatus.LastDay => "Last Day",
        TrackingStatus.LastWeek => "Last Week",
        _ => status.ToString(),
    };

    private async Task ReconcileDueStatesAsync(Guid ownerUserId)
    {
        var trackings = await _context.Trackings
            .Include(tracking => tracking.Character)
            .Include(tracking => tracking.Content)
            .Where(tracking => tracking.Character.OwnerUserId == ownerUserId
                && tracking.Content.OwnerUserId == ownerUserId)
            .ToListAsync();
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (trackings.Any(tracking => TrackingResetTransitions.Apply(tracking, now)))
            await _context.SaveChangesAsync();
    }
}
