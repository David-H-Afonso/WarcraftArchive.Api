using WarcraftArchive.Api.Domain.Entities.Auth;

namespace WarcraftArchive.Api.Domain.Entities.Integrations;

public sealed class BattleNetConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string BattleNetAccountId { get; set; } = string.Empty;
    public string? BattleTag { get; set; }
    public string Region { get; set; } = "eu";
    public string Locale { get; set; } = "es_ES";
    public string GrantedScopes { get; set; } = "openid wow.profile";
    public string Status { get; set; } = "active";
    public string? AccessTokenProtected { get; set; }
    public string? RefreshTokenProtected { get; set; }
    public DateTime? AccessTokenExpiresAt { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public DateTime? LastErrorAt { get; set; }
    public string? LastErrorCode { get; set; }
    public string? SelectedRealmsJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public User User { get; set; } = null!;
    public ICollection<WowAccount> WowAccounts { get; set; } = [];
    public ICollection<ExternalIdentity> ExternalIdentities { get; set; } = [];
}
