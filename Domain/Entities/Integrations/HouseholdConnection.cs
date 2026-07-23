using WarcraftArchive.Api.Domain.Entities.Auth;

namespace WarcraftArchive.Api.Domain.Entities.Integrations;

public class HouseholdConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public string GrantedScopes { get; set; } = string.Empty;
    public string Status { get; set; } = "active";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public User User { get; set; } = null!;
    public ICollection<HouseholdAuthorizationCode> AuthorizationCodes { get; set; } = [];
    public ICollection<HouseholdAccessToken> AccessTokens { get; set; } = [];
    public ICollection<HouseholdRefreshToken> RefreshTokens { get; set; } = [];
}
