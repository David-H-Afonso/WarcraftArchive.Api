namespace WarcraftArchive.Api.Contracts;

public sealed record CreateAppearanceSetRequest(string ExternalId, string Name, string? Expansion = null, string? ClassRestriction = null);
public sealed record CreateAppearanceRequest(string ExternalId, string Name, string Slot, string? ArmorOrWeaponType = null, string? ClassRestriction = null, string? SpecRestriction = null, string? RaceRestriction = null, string? IconUrl = null);
public sealed record CreateAppearanceSourceRequest(string SourceType, string Name, string? ItemExternalId = null, string? Difficulty = null, string? BossName = null, Guid? MountSourceId = null);
public sealed record AppearanceOwnershipRequest(Guid? CharacterId, bool IsCollected, bool IsUsable, string Source = "manual");
public sealed record AppearanceSourceResponse(Guid Id, string SourceType, string Name, string? ItemExternalId, string? Difficulty, string? BossName);
public sealed record AppearanceResponse(Guid Id, string ExternalId, string Name, string Slot, string? ArmorOrWeaponType, string? ClassRestriction, string? SpecRestriction, string? RaceRestriction, bool IsCollected, bool IsUsable, IReadOnlyList<AppearanceSourceResponse> Sources);
public sealed record AppearanceSetResponse(Guid Id, string ExternalId, string Name, string? Expansion, string? ClassRestriction, int TotalPieces, int CollectedPieces, int MissingPieces, double ProgressRatio, IReadOnlyList<AppearanceResponse> Pieces, string? NextSource);
