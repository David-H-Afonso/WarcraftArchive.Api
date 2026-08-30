using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Catalog;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class CatalogEntryConfiguration : IEntityTypeConfiguration<CatalogEntry>
{
    public void Configure(EntityTypeBuilder<CatalogEntry> entity)
    {
        entity.HasKey(entry => entry.Id);
        entity.HasIndex(entry => new
        {
            entry.SourceProvider,
            entry.EntityType,
            entry.ExternalId,
            entry.Namespace,
            entry.Locale,
        }).IsUnique();
        entity.HasIndex(entry => new { entry.EntityType, entry.IsAvailable, entry.ExpiresAt });
        entity.HasIndex(entry => entry.SearchText);
        entity.Property(entry => entry.SourceProvider).IsRequired().HasMaxLength(50);
        entity.Property(entry => entry.EntityType).IsRequired().HasMaxLength(50);
        entity.Property(entry => entry.ExternalId).IsRequired().HasMaxLength(200);
        entity.Property(entry => entry.Namespace).IsRequired().HasMaxLength(100);
        entity.Property(entry => entry.Locale).IsRequired().HasMaxLength(20);
        entity.Property(entry => entry.Name).IsRequired().HasMaxLength(300);
        entity.Property(entry => entry.FallbackName).HasMaxLength(300);
        entity.Property(entry => entry.Description).HasMaxLength(4000);
        entity.Property(entry => entry.IconUrl).HasMaxLength(2000);
        entity.Property(entry => entry.LocalImageStorageKey).HasMaxLength(500);
        entity.Property(entry => entry.LocalImageContentType).HasMaxLength(200);
        entity.Property(entry => entry.LocalImageHash).HasMaxLength(64);
        entity.Property(entry => entry.SourceUrl).HasMaxLength(2000);
        entity.Property(entry => entry.AliasesJson).IsRequired().HasColumnType("TEXT");
        entity.Property(entry => entry.SearchText).IsRequired().HasMaxLength(5000);
        entity.Property(entry => entry.PayloadJson).IsRequired().HasColumnType("TEXT");
        entity.Property(entry => entry.PayloadHash).IsRequired().HasMaxLength(64);
        entity.Property(entry => entry.CurrentRevisionNumber).IsRequired();
        entity.Property(entry => entry.LicenseOrPolicy).IsRequired().HasMaxLength(200);
    }
}
