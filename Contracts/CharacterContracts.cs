namespace WarcraftArchive.Api.Contracts;

public record CreateCharacterRequest(
    string Name,
    int? Level,
    string Class,
    string? Race,
    string? Covenant,
    Guid? WarbandId,
    Guid? OwnerUserId);

public record UpdateCharacterRequest(
    string Name,
    int? Level,
    string Class,
    string? Race,
    string? Covenant,
    Guid? WarbandId);

public record MergeCharactersRequest(Guid SourceCharacterId, Guid TargetCharacterId);

public record CharacterMergeResponse(Guid KeptCharacterId, Guid RemovedCharacterId, int TrackingsMoved, int ActivitiesMoved, int ReferencesMoved);

public record CharacterDto(
    Guid Id,
    string Name,
    int? Level,
    string Class,
    string? Race,
    string? Covenant,
    Guid? WarbandId,
    string? WarbandName,
    string? WarbandColor,
    Guid? OwnerUserId,
    string? OwnerUserName,
    string? ImageUrl,
    string? ImageSource,
    string? RealmSlug,
    string? ExternalAccountId,
    bool IsExternal,
    DateTime CreatedAt,
    DateTime UpdatedAt);
