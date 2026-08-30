namespace WarcraftArchive.Api.Contracts;

public sealed record CreateMountRequest(string ExternalId, string Name, string? Description = null, string? IconUrl = null);
public sealed record FollowCatalogMountRequest(Guid CatalogEntryId);
public sealed record CreateMountSourceRequest(string Type, string Name, string? Description = null, Guid? CharacterId = null, double? DropRate = null, string? DropRateType = null, string? ResetFrequency = null, IReadOnlyList<CreateMountRequirementRequest>? Requirements = null);
public sealed record CreateMountRequirementRequest(string Kind, string Description, Guid? ReferenceId = null, string? ReferenceValue = null, bool IsSatisfied = false);
public sealed record MountOwnershipRequest(Guid? CharacterId, bool IsOwned, string Source = "manual");
public sealed record MountAttemptRequest(Guid? CharacterId, DateTime? AttemptedAt = null, string? Note = null, string Source = "manual");
public sealed record MountSourceResponse(Guid Id, string Type, string Name, string? Description, Guid? CharacterId, double? DropRate, string? DropRateType, DateTime? NextResetAt, bool IsAvailable, IReadOnlyList<MountRequirementResponse> Requirements, int AttemptCount);
public sealed record MountRequirementResponse(string Kind, string Description, bool IsSatisfied);
public sealed record MountResponse(Guid Id, string ExternalId, string Name, string? Description, string? IconUrl, bool IsAvailable, bool IsFollowed, bool IsOwned, bool IsUsable, IReadOnlyList<MountSourceResponse> Sources, DateTime? LastAttemptAt, double? CumulativeChance);
public sealed record MountAttemptResponse(Guid Id, Guid MountSourceId, Guid? CharacterId, DateTime AttemptedAt, string Source, string? Note);
