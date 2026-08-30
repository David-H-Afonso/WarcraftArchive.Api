namespace WarcraftArchive.Api.Domain.Entities.Catalog;

public sealed class CatalogEntryRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CatalogEntryId { get; set; }
    public int RevisionNumber { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string PayloadHash { get; set; } = string.Empty;
    public string ChangedPathsJson { get; set; } = "[]";
    public DateTime FetchedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public CatalogEntry CatalogEntry { get; set; } = null!;
}
