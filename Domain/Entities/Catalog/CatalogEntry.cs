namespace WarcraftArchive.Api.Domain.Entities.Catalog;

public sealed class CatalogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SourceProvider { get; set; } = "blizzard";
    public string EntityType { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public string Locale { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? FallbackName { get; set; }
    public string? Description { get; set; }
    public string? IconUrl { get; set; }
    public string? LocalImageStorageKey { get; set; }
    public string? LocalImageContentType { get; set; }
    public string? LocalImageHash { get; set; }
    public DateTime? LocalImageFetchedAt { get; set; }
    public string? SourceUrl { get; set; }
    public string AliasesJson { get; set; } = "[]";
    public string SearchText { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string PayloadHash { get; set; } = string.Empty;
    public int CurrentRevisionNumber { get; set; }
    public string LicenseOrPolicy { get; set; } = "Blizzard Developer API terms";
    public bool IsAvailable { get; set; } = true;
    public DateTime FetchedAt { get; set; }
    public DateTime ValidatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? LastChangedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
