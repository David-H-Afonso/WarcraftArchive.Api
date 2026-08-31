using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Goals;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class GoalService : IGoalService
{
    private static readonly HashSet<string> ValidActions = ["done", "attempt", "got_it", "skip"];
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly string _timeZoneId;

    public GoalService(AppDbContext context, TimeProvider timeProvider, IOptions<GoalSettings> settings)
    {
        _context = context;
        _timeProvider = timeProvider;
        _timeZoneId = string.IsNullOrWhiteSpace(settings.Value.DefaultTimeZoneId) ? "UTC" : settings.Value.DefaultTimeZoneId;
    }

    public async Task<IReadOnlyList<GoalResponse>> GetAllAsync(Guid ownerUserId, bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        var goals = await Query(ownerUserId, includeArchived).OrderBy(goal => goal.Priority).ThenBy(goal => goal.Name).ToListAsync(cancellationToken);
        return goals.Select(ToResponse).ToArray();
    }

    public async Task<GoalResponse?> GetAsync(Guid ownerUserId, Guid goalId, CancellationToken cancellationToken = default)
    {
        var goal = await Query(ownerUserId, true).FirstOrDefaultAsync(candidate => candidate.Id == goalId, cancellationToken);
        return goal == null ? null : ToResponse(goal);
    }

    public async Task<GoalResponse?> CreateAsync(Guid ownerUserId, CreateGoalRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Priority is < 1 or > 5) return null;
        if (request.PreferredCharacterId.HasValue && !await _context.Characters.AnyAsync(character => character.Id == request.PreferredCharacterId && character.OwnerUserId == ownerUserId, cancellationToken)) return null;
        if (request.CharacterGroupId.HasValue && !await _context.Warbands.AnyAsync(group => group.Id == request.CharacterGroupId && group.OwnerUserId == ownerUserId, cancellationToken)) return null;
        if (request.ScopeType is not ("character" or "character_group" or "warband")) return null;

        var now = UtcNow();
        var goal = new Goal
        {
            OwnerUserId = ownerUserId,
            Name = request.Name.Trim(),
            Description = Trim(request.Description, 2000),
            ScopeType = request.ScopeType == "warband" ? "character_group" : request.ScopeType,
            PreferredCharacterId = request.PreferredCharacterId,
            CharacterGroupId = request.CharacterGroupId,
            Priority = request.Priority,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var steps = request.Steps ?? [];
        foreach (var stepRequest in steps.OrderBy(step => step.SortOrder))
        {
            if (string.IsNullOrWhiteSpace(stepRequest.Name)) return null;
            var step = new GoalStep
            {
                Goal = goal,
                Name = stepRequest.Name.Trim(),
                Description = Trim(stepRequest.Description, 2000),
                SortOrder = stepRequest.SortOrder,
                CompletionMode = stepRequest.CompletionMode,
                CreatedAt = now,
                UpdatedAt = now,
            };
            if (stepRequest.ResetFrequency != null) step.ResetRule = BuildResetRule(stepRequest.ResetFrequency, now);
            foreach (var requirement in stepRequest.Requirements ?? [])
                step.Requirements.Add(new Requirement
                {
                    GroupKey = string.IsNullOrWhiteSpace(requirement.GroupKey) ? "default" : requirement.GroupKey.Trim(),
                    Kind = requirement.Kind.Trim().ToLowerInvariant(),
                    ReferenceType = Trim(requirement.ReferenceType, 50),
                    ReferenceId = requirement.ReferenceId,
                    ReferenceValue = Trim(requirement.ReferenceValue, 500),
                    IsSatisfied = requirement.IsSatisfied,
                    CreatedAt = now,
                });
            foreach (var activityRequest in stepRequest.Activities ?? [])
            {
                if (activityRequest.CharacterId.HasValue && !await _context.Characters.AnyAsync(character => character.Id == activityRequest.CharacterId && character.OwnerUserId == ownerUserId, cancellationToken)) return null;
                var activity = new Activity
                {
                    GoalStep = step,
                    CharacterId = activityRequest.CharacterId,
                    Name = activityRequest.Name.Trim(),
                    Description = Trim(activityRequest.Description, 2000),
                    Priority = Math.Clamp(activityRequest.Priority, 1, 5),
                    SourceType = Trim(activityRequest.SourceType, 50),
                    SourceId = Trim(activityRequest.SourceId, 200),
                    ResetFrequency = Trim(activityRequest.ResetFrequency, 30)?.ToLowerInvariant(),
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                if (activityRequest.ResetFrequency != null) activity.NextResetAt = GetNextReset(activityRequest.ResetFrequency, now);
                step.Activities.Add(activity);
            }
            goal.Steps.Add(step);
        }
        _context.Goals.Add(goal);
        await _context.SaveChangesAsync(cancellationToken);
        return ToResponse(goal);
    }

    public async Task<bool> ArchiveAsync(Guid ownerUserId, Guid goalId, CancellationToken cancellationToken = default)
    {
        var goal = await _context.Goals.FirstOrDefaultAsync(candidate => candidate.Id == goalId && candidate.OwnerUserId == ownerUserId, cancellationToken);
        if (goal == null) return false;
        goal.IsArchived = true;
        goal.UpdatedAt = UtcNow();
        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<TodayResponse> GetTodayAsync(Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        await EnsureLegacyTrackingActivitiesAsync(ownerUserId, cancellationToken);
        var activities = await _context.Activities
            .Include(activity => activity.GoalStep).ThenInclude(step => step.Goal)
            .Include(activity => activity.Completions)
            .Where(activity => activity.GoalStep.Goal.OwnerUserId == ownerUserId && !activity.GoalStep.Goal.IsArchived)
            .ToListAsync(cancellationToken);
        var now = UtcNow();
        var characterIds = activities.Where(activity => activity.CharacterId.HasValue).Select(activity => activity.CharacterId!.Value).Distinct().ToArray();
        var characterDetails = await _context.Characters.AsNoTracking()
            .Where(character => characterIds.Contains(character.Id))
            .ToDictionaryAsync(character => character.Id, character => new CharacterDetails(character.Name, character.Race), cancellationToken);
        var result = activities.Select(activity => ToTodayActivityResponse(activity, now, characterDetails))
            .Where(activity => activity.Status == "available")
            .OrderBy(activity => activity.Priority).ThenBy(activity => activity.Name).ToArray();
        return new TodayResponse(result, now);
    }

    private async Task EnsureLegacyTrackingActivitiesAsync(Guid ownerUserId, CancellationToken cancellationToken)
    {
        var trackings = await _context.Trackings
            .Include(tracking => tracking.Character)
            .Include(tracking => tracking.Content)
            .Where(tracking => tracking.Character.OwnerUserId == ownerUserId
                && tracking.Content.OwnerUserId == ownerUserId)
            .ToListAsync(cancellationToken);
        if (trackings.Count == 0) return;

        var now = UtcNow();
        foreach (var tracking in trackings) TrackingResetTransitions.Apply(tracking, now);
        var existingActivities = await _context.Activities
            .Include(activity => activity.Completions)
            .Include(activity => activity.GoalStep).ThenInclude(step => step.Goal)
            .Where(activity => activity.GoalStep.Goal.OwnerUserId == ownerUserId
                && activity.SourceType == "legacy_tracking")
            .ToListAsync(cancellationToken);
        foreach (var tracking in trackings)
        {
            var existing = existingActivities.FirstOrDefault(activity => activity.SourceId == tracking.Id.ToString());
            if (existing != null)
            {
                existing.CharacterId = tracking.CharacterId;
                existing.Name = $"Complete {tracking.Content.Name}";
                existing.Description = tracking.Comment;
                existing.Priority = tracking.Status == Domain.Enums.TrackingStatus.Finished ? 5 : 3;
                existing.ResetFrequency = FrequencyName(tracking.Frequency);
                existing.GoalStep.Name = tracking.Content.Name;
                existing.GoalStep.Description = tracking.Comment;
                existing.GoalStep.Goal.Name = $"{tracking.Content.Name} · {tracking.Character.Name}";
                existing.GoalStep.Goal.PreferredCharacterId = tracking.CharacterId;
                SyncLegacyCompletion(existing, tracking, ownerUserId, now);
                continue;
            }
            var goal = new Goal
            {
                OwnerUserId = ownerUserId,
                Name = $"{tracking.Content.Name} · {tracking.Character.Name}",
                Description = "Imported from existing progress tracking.",
                ScopeType = "character",
                PreferredCharacterId = tracking.CharacterId,
                Priority = tracking.Status == Domain.Enums.TrackingStatus.Finished ? 5 : 3,
                CreatedAt = now,
                UpdatedAt = now,
            };
            var step = new GoalStep
            {
                Goal = goal,
                Name = tracking.Content.Name,
                Description = tracking.Comment,
                SortOrder = 0,
                CreatedAt = now,
                UpdatedAt = now,
            };
            var activity = new Activity
            {
                GoalStep = step,
                CharacterId = tracking.CharacterId,
                Name = $"Complete {tracking.Content.Name}",
                Description = tracking.Comment,
                Priority = tracking.Status == Domain.Enums.TrackingStatus.Finished ? 5 : 3,
                SourceType = "legacy_tracking",
                SourceId = tracking.Id.ToString(),
                ResetFrequency = FrequencyName(tracking.Frequency),
                CreatedAt = now,
                UpdatedAt = now,
            };
            if (tracking.Status == Domain.Enums.TrackingStatus.Finished)
            {
                activity.NextResetAt = GetNextReset(activity.ResetFrequency, now);
                step.Status = "completed";
                _context.ActivityCompletions.Add(new ActivityCompletion
                {
                    Activity = activity,
                    OwnerUserId = ownerUserId,
                    Action = "done",
                    Note = "Imported from existing tracking status.",
                    CompletedAt = tracking.LastCompletedAt ?? now,
                });
            }
            step.Activities.Add(activity);
            goal.Steps.Add(step);
            _context.Goals.Add(goal);
        }
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<GoalActionResponse?> ApplyActionAsync(Guid ownerUserId, Guid activityId, GoalActionRequest request, CancellationToken cancellationToken = default)
    {
        var action = request.Action.Trim().ToLowerInvariant();
        if (!ValidActions.Contains(action)) return null;
        var activity = await _context.Activities.Include(candidate => candidate.GoalStep).ThenInclude(step => step.Goal)
            .FirstOrDefaultAsync(candidate => candidate.Id == activityId && candidate.GoalStep.Goal.OwnerUserId == ownerUserId, cancellationToken);
        if (activity == null) return null;
        var now = UtcNow();
        _context.ActivityCompletions.Add(new ActivityCompletion
        {
            ActivityId = activityId,
            OwnerUserId = ownerUserId,
            Action = action,
            Note = Trim(request.Note, 1000),
            CompletedAt = now,
        });
        if (action is "done" or "got_it" or "skip")
            activity.NextResetAt = activity.ResetFrequency == null ? null : GetNextReset(activity.ResetFrequency, now);
        if (activity.SourceType == "legacy_tracking" && Guid.TryParse(activity.SourceId, out var trackingId))
        {
            var tracking = await _context.Trackings.FirstOrDefaultAsync(candidate => candidate.Id == trackingId, cancellationToken);
            if (tracking != null && action is "done" or "got_it")
            {
                tracking.Status = Domain.Enums.TrackingStatus.Finished;
                tracking.LastCompletedAt = now;
            }
        }
        activity.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        return new GoalActionResponse(activityId, action, action switch { "attempt" => "available", "skip" => "skipped", _ => "completed" }, now);
    }

    public async Task<bool> UndoActionAsync(Guid ownerUserId, Guid completionId, CancellationToken cancellationToken = default)
    {
        var completion = await _context.ActivityCompletions.Include(candidate => candidate.Activity).ThenInclude(activity => activity.GoalStep).ThenInclude(step => step.Goal)
            .FirstOrDefaultAsync(candidate => candidate.Id == completionId && candidate.OwnerUserId == ownerUserId && candidate.UndoneAt == null, cancellationToken);
        if (completion == null) return false;
        completion.UndoneAt = UtcNow();
        if (!completion.Activity.Completions.Any(candidate => candidate.UndoneAt == null && candidate.Id != completion.Id))
            completion.Activity.NextResetAt = null;
        completion.Activity.UpdatedAt = UtcNow();
        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<Goal> Query(Guid ownerUserId, bool includeArchived) => _context.Goals.AsNoTracking()
        .Include(goal => goal.Steps).ThenInclude(step => step.Requirements)
        .Include(goal => goal.Steps).ThenInclude(step => step.ResetRule)
        .Include(goal => goal.Steps).ThenInclude(step => step.Activities).ThenInclude(activity => activity.Completions)
        .Where(goal => goal.OwnerUserId == ownerUserId && (includeArchived || !goal.IsArchived));

    private GoalResponse ToResponse(Goal goal) => new(goal.Id, goal.Name, goal.Description, goal.ScopeType, goal.PreferredCharacterId, goal.CharacterGroupId, goal.Priority, goal.IsArchived,
        goal.Steps.OrderBy(step => step.SortOrder).Select(step =>
        {
            var status = CalculateStepStatus(step, UtcNow());
            return new GoalStepResponse(step.Id, step.Name, step.Description, step.SortOrder, status, step.Activities.Select(activity => activity.NextResetAt).Where(value => value.HasValue).OrderBy(value => value).FirstOrDefault(),
                step.Requirements.Select(requirement => new RequirementResponse(requirement.Id, requirement.GroupKey, requirement.Kind, requirement.ReferenceType, requirement.ReferenceId, requirement.ReferenceValue, requirement.IsSatisfied)).ToArray(),
                step.Activities.Select(activity => ToActivityResponse(activity, UtcNow())).ToArray());
        }).ToArray());

    private ActivityResponse ToActivityResponse(Activity activity, DateTime now)
    {
        var last = LastTerminalCompletion(activity);
        var status = CalculateActivityStatus(activity, now);
        return new ActivityResponse(activity.Id, activity.CharacterId, null, null, activity.GoalStep.Goal.Name, activity.Name, activity.Description, GetSourceLabel(activity), activity.Priority, status, activity.NextResetAt, activity.ResetFrequency, last?.CompletedAt, last?.Action);
    }

    private ActivityResponse ToTodayActivityResponse(Activity activity, DateTime now, IReadOnlyDictionary<Guid, CharacterDetails> characterDetails)
    {
        var response = ToActivityResponse(activity, now);
        return response with
        {
            CharacterName = activity.CharacterId.HasValue && characterDetails.TryGetValue(activity.CharacterId.Value, out var character) ? character.Name : null,
            CharacterRace = activity.CharacterId.HasValue && characterDetails.TryGetValue(activity.CharacterId.Value, out character) ? character.Race : null,
        };
    }

    private static string? GetSourceLabel(Activity activity) => activity.SourceType switch
    {
        "legacy_tracking" => "Existing progress tracker",
        "mount" => activity.Description,
        _ => activity.SourceType,
    };

    private static string CalculateStepStatus(GoalStep step, DateTime now)
    {
        if (step.Activities.Count > 0 && step.Activities.All(activity => ToStatus(activity, now) == "completed")) return "completed";
        var groups = step.Requirements.GroupBy(requirement => requirement.GroupKey);
        if (groups.Any(group => !group.Any(requirement => requirement.IsSatisfied))) return "blocked";
        if (step.Activities.Any(activity => ToStatus(activity, now) == "waiting_reset")) return "waiting_reset";
        return "available";
    }

    private static string ToStatus(Activity activity, DateTime now)
    {
        return CalculateActivityStatus(activity, now);
    }

    private static string CalculateActivityStatus(Activity activity, DateTime now)
    {
        var last = LastTerminalCompletion(activity);
        if (last == null) return "available";
        if (activity.NextResetAt.HasValue && activity.NextResetAt <= now) return "available";
        if (last.Action == "skip") return "skipped";
        return activity.NextResetAt.HasValue ? "waiting_reset" : "completed";
    }

    private static ActivityCompletion? LastTerminalCompletion(Activity activity) => activity.Completions
        .Where(completion => completion.UndoneAt == null && completion.Action is "done" or "got_it" or "skip")
        .OrderByDescending(completion => completion.CompletedAt)
        .FirstOrDefault();

    private void SyncLegacyCompletion(Activity activity, Domain.Entities.Warcraft.Tracking tracking, Guid ownerUserId, DateTime now)
    {
        var active = LastTerminalCompletion(activity);
        if (tracking.Status == Domain.Enums.TrackingStatus.Finished)
        {
            var completedAt = tracking.LastCompletedAt ?? now;
            if (active == null)
                activity.Completions.Add(new ActivityCompletion { OwnerUserId = ownerUserId, Action = "done", Note = "Synchronized from progress tracking.", CompletedAt = completedAt });
            activity.NextResetAt = GetNextReset(activity.ResetFrequency ?? FrequencyName(tracking.Frequency), completedAt);
        }
        else if (active != null && active.Action != "skip")
        {
            active.UndoneAt = now;
            activity.NextResetAt = null;
        }
    }

    private static string FrequencyName(Domain.Enums.Frequency frequency) => frequency.ToString().ToLowerInvariant();

    private ResetRule BuildResetRule(string frequency, DateTime now) => new() { Frequency = frequency.Trim().ToLowerInvariant(), TimeZoneId = _timeZoneId, ResetTime = new TimeSpan(15, 0, 0), CreatedAt = now };

    private DateTime? GetNextReset(string frequency, DateTime now)
    {
        return WowResetSchedule.GetNextResetUtc(frequency, now);
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
    private static string? Trim(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, max)];

    private sealed record CharacterDetails(string Name, string? Race);
}
