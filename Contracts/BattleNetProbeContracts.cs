namespace WarcraftArchive.Api.Contracts;

public sealed record BattleNetProbeResourceSummary(string Status, int? ItemCount);

public sealed record BattleNetProbeSummary(
    bool IdentityReceived,
    bool RefreshTokenReturned,
    int AccessTokenExpiresIn,
    int AccountCount,
    int CharacterCount,
    IReadOnlyDictionary<string, BattleNetProbeResourceSummary> Resources);

public sealed record BattleNetProbeCompletion(BattleNetProbeSummary? Summary, string? Error);
