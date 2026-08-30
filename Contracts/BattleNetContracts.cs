namespace WarcraftArchive.Api.Contracts;

public sealed record BattleNetAuthorizationResponse(string AuthorizationUrl);

public sealed record BattleNetCallbackResponse(
    BattleNetConnectionResponse? Connection,
    string? Error);

public sealed record BattleNetConnectionResponse(
    Guid Id,
    string AccountId,
    string? BattleTag,
    string Region,
    string Locale,
    string Status,
    bool CanSync,
    DateTime? AccessTokenExpiresAt,
    DateTime? LastSyncedAt,
    DateTime? LastErrorAt,
    string? LastErrorCode,
    IReadOnlyList<BattleNetWowAccountResponse> Accounts);

public sealed record BattleNetWowAccountResponse(
    Guid Id,
    string ExternalId,
    string Region,
    string Status,
    IReadOnlyList<BattleNetCharacterResponse> Characters);

public sealed record BattleNetCharacterResponse(
    Guid Id,
    Guid? LocalCharacterId,
    string ExternalId,
    string? Name,
    string? RealmSlug,
    string? Faction,
    string? ClassName,
    string? RaceName,
    int? Level,
    string Status,
    DateTime LastSeenAt);

public sealed record BattleNetOperationResponse(
    bool Succeeded,
    string? Error,
    BattleNetConnectionResponse? Connection = null);
