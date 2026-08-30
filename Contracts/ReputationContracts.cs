namespace WarcraftArchive.Api.Contracts;

public sealed record CreateFactionRequest(string ExternalId, string Name, string? IconUrl = null, string Locale = "es_ES");
public sealed record CreateReputationTrackRequest(Guid FactionId, string Name, string ProgressType = "classic", string ScopeType = "character", Guid? CharacterId = null, int CurrentPoints = 0, int TargetPoints = 42000, int CurrentLevel = 0, int TargetLevel = 0, int? ParagonThreshold = null);
public sealed record ReputationProgressRequest(int CurrentPoints, int CurrentLevel, string Source = "manual", string? Note = null);
public sealed record CreateReputationSourceRequest(string Type, string Name, int Points, int? LimitPerDay = null, int? LimitPerWeek = null, int? MinimumLevel = null, DateTime? NextResetAt = null);
public sealed record CreateReputationRewardRequest(string RewardType, string Name, int RequiredLevel, Guid? ReferenceId = null);
public sealed record FactionResponse(Guid Id, string ExternalId, string Name, string? IconUrl, string Locale);
public sealed record ReputationSourceResponse(Guid Id, string Type, string Name, int Points, int? LimitPerDay, int? LimitPerWeek, int? MinimumLevel, DateTime? NextResetAt, bool IsAvailable);
public sealed record ReputationRewardResponse(Guid Id, string RewardType, string Name, int RequiredLevel, Guid? ReferenceId, bool IsClaimed);
public sealed record ReputationTrackResponse(Guid Id, FactionResponse Faction, string Name, string ProgressType, string ScopeType, Guid? CharacterId, int CurrentPoints, int TargetPoints, int PointsRemaining, int CurrentLevel, int TargetLevel, int? ParagonThreshold, double ProgressRatio, string NextAction, IReadOnlyList<ReputationSourceResponse> Sources, IReadOnlyList<ReputationRewardResponse> Rewards);
