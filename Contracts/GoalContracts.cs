namespace WarcraftArchive.Api.Contracts;

public sealed record CreateGoalRequest(
    string Name,
    string? Description = null,
    string ScopeType = "character",
    Guid? PreferredCharacterId = null,
    Guid? CharacterGroupId = null,
    int Priority = 3,
    IReadOnlyList<CreateGoalStepRequest>? Steps = null);

public sealed record CreateGoalStepRequest(
    string Name,
    string? Description = null,
    int SortOrder = 0,
    string? CompletionMode = "done",
    string? ResetFrequency = null,
    IReadOnlyList<CreateRequirementRequest>? Requirements = null,
    IReadOnlyList<CreateActivityRequest>? Activities = null);

public sealed record CreateRequirementRequest(
    string GroupKey = "default",
    string Kind = "manual",
    string? ReferenceType = null,
    Guid? ReferenceId = null,
    string? ReferenceValue = null,
    bool IsSatisfied = false);

public sealed record CreateActivityRequest(
    string Name,
    string? Description = null,
    Guid? CharacterId = null,
    int Priority = 3,
    string? SourceType = null,
    string? SourceId = null,
    string? ResetFrequency = null);

public sealed record GoalActionRequest(
    string Action,
    string? Note = null);

public sealed record GoalResponse(
    Guid Id,
    string Name,
    string? Description,
    string ScopeType,
    Guid? PreferredCharacterId,
    Guid? CharacterGroupId,
    int Priority,
    bool IsArchived,
    IReadOnlyList<GoalStepResponse> Steps);

public sealed record GoalStepResponse(
    Guid Id,
    string Name,
    string? Description,
    int SortOrder,
    string Status,
    DateTime? NextResetAt,
    IReadOnlyList<RequirementResponse> Requirements,
    IReadOnlyList<ActivityResponse> Activities);

public sealed record RequirementResponse(
    Guid Id,
    string GroupKey,
    string Kind,
    string? ReferenceType,
    Guid? ReferenceId,
    string? ReferenceValue,
    bool IsSatisfied);

public sealed record ActivityResponse(
    Guid Id,
    Guid? CharacterId,
    string? CharacterName,
    string? CharacterRace,
    string? GoalName,
    string Name,
    string? Description,
    string? SourceLabel,
    int Priority,
    string Status,
    DateTime? NextResetAt,
    string? ResetFrequency,
    DateTime? LastCompletedAt,
    string? LastAction);

public sealed record TodayResponse(IReadOnlyList<ActivityResponse> Activities, DateTime GeneratedAt);

public sealed record GoalActionResponse(Guid ActivityId, string Action, string Status, DateTime RecordedAt);
