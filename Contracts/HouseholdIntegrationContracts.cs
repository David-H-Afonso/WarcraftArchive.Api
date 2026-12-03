using WarcraftArchive.Api.Domain.Enums;

namespace WarcraftArchive.Api.Contracts;

public sealed record HouseholdAuthorizeRequest
{
    public string ClientId { get; init; } = string.Empty;
    public string RedirectUri { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string CodeChallenge { get; init; } = string.Empty;
    public string CodeChallengeMethod { get; init; } = string.Empty;
    public IReadOnlyList<string> Scopes { get; init; } = [];
    public bool Approved { get; init; } = true;
}

public sealed record HouseholdAuthorizeResponse(string RedirectUrl);

public sealed record HouseholdTokenRequest
{
    public string GrantType { get; init; } = string.Empty;
    public string ClientId { get; init; } = string.Empty;
    public string? RedirectUri { get; init; }
    public string? Code { get; init; }
    public string? CodeVerifier { get; init; }
    public string? RefreshToken { get; init; }
    public bool PersistentRefreshGrant { get; init; }
}

public sealed record HouseholdAccountResponse(Guid Id, string DisplayName);

public sealed record HouseholdTokenResponse(
    string TokenType,
    string AccessToken,
    int ExpiresIn,
    string RefreshToken,
    int RefreshExpiresIn,
    string Scope,
    Guid ConnectionId,
    HouseholdAccountResponse Account,
    bool PersistentRefreshGrant = false);

public sealed record HouseholdRevokeRequest
{
    public string Token { get; init; } = string.Empty;
    public string? TokenTypeHint { get; init; }
}

public sealed record HouseholdMeResponse(
    Guid ConnectionId,
    HouseholdAccountResponse Account,
    IReadOnlyList<string> Scopes);

public sealed record HouseholdOAuthError(string Error);

public sealed record UpdateHouseholdTrackingStatusRequest(TrackingStatus Status);

public sealed record HouseholdTrackingStatusDetail(
    Guid Id,
    Guid CharacterId,
    string CharacterName,
    string? CharacterClass,
    string? CharacterRace,
    Guid ContentId,
    string ContentName,
    string Expansion,
    int Difficulty,
    string DifficultyLabel,
    int Frequency,
    string Period,
    int Status,
    string StatusLabel,
    string? Comment,
    DateTime? LastCompletedAt,
    DateTime UpdatedAt);
