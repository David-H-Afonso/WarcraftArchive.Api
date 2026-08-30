namespace WarcraftArchive.Api.Domain.Entities.Integrations;

public sealed class BattleNetOAuthState
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string StateHash { get; set; } = string.Empty;
    public string CodeVerifierProtected { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
