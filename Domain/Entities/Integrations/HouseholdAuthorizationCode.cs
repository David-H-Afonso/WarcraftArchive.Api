namespace WarcraftArchive.Api.Domain.Entities.Integrations;

public class HouseholdAuthorizationCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConnectionId { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public string CodeChallenge { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }

    public HouseholdConnection Connection { get; set; } = null!;
}
