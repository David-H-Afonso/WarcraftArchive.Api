using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Catalog;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class CatalogEntryRevisionConfiguration : IEntityTypeConfiguration<CatalogEntryRevision>
{
    public void Configure(EntityTypeBuilder<CatalogEntryRevision> entity)
    {
        entity.HasKey(revision => revision.Id);
        entity.HasIndex(revision => new { revision.CatalogEntryId, revision.RevisionNumber }).IsUnique();
        entity.Property(revision => revision.PayloadJson).IsRequired().HasColumnType("TEXT");
        entity.Property(revision => revision.PayloadHash).IsRequired().HasMaxLength(64);
        entity.Property(revision => revision.ChangedPathsJson).IsRequired().HasColumnType("TEXT");
        entity.HasOne(revision => revision.CatalogEntry)
            .WithMany()
            .HasForeignKey(revision => revision.CatalogEntryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
