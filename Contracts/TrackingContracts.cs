using WarcraftArchive.Api.Domain.Enums;

namespace WarcraftArchive.Api.Contracts;

public record CreateTrackingRequest(
    Guid CharacterId,
    Guid ContentId,
    DifficultyFlags Difficulty,
    Frequency Frequency,
    TrackingStatus Status = TrackingStatus.NotStarted,
    string? Comment = null,
    DateTime? LastCompletedAt = null);

public record UpdateTrackingRequest(
    DifficultyFlags Difficulty,
    Frequency Frequency,
    TrackingStatus Status,
    string? Comment,
    DateTime? LastCompletedAt);

public record TrackingDto(
    Guid Id,
    Guid CharacterId,
    string CharacterName,
    string? CharacterClass,
    string? CharacterRace,
    Guid ContentId,
    string ContentName,
    string Expansion,
    string? ContentComment,
    DifficultyFlags Difficulty,
    Frequency Frequency,
    TrackingStatus Status,
    string? Comment,
    DateTime? LastCompletedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record TrackingActionRequest(string Action, string? Note = null);

public sealed record TrackingActionResponse(
    Guid TrackingId,
    string Action,
    TrackingStatus Status,
    DateTime RecordedAt);

public sealed record TodayResponse(IReadOnlyList<TrackingDto> Trackings, DateTime GeneratedAt);

// ── Dashboard ─────────────────────────────────────────────────────────────────
public record WeeklyDashboardDto(
    int Total,
    int NotStarted,
    int Pending,
    int InProgress,
    int LastDay,
    int LastWeek,
    int Finished,
    List<TrackingDto> Items);

/// <summary>Small, non-PII status contract for server-to-server reads.</summary>
public record QuickStatusDashboardDto(
    int Total,
    int NotStarted,
    int Pending,
    int InProgress,
    int LastDay,
    int LastWeek,
    int Finished,
    DateTime GeneratedAtUtc);
