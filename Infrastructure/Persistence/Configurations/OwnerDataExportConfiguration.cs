using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class OwnerDataExportConfiguration : IEntityTypeConfiguration<OwnerDataExport>
{
    public void Configure(EntityTypeBuilder<OwnerDataExport> entity)
    {
        entity.HasKey(export => export.Id);
        entity.HasIndex(export => new { export.OwnerUserId, export.CreatedAt });
        entity.HasIndex(export => export.ContentHash);
        entity.Property(export => export.Status).IsRequired().HasMaxLength(30);
        entity.Property(export => export.StorageKey).IsRequired().HasMaxLength(500);
        entity.Property(export => export.ContentHash).IsRequired().HasMaxLength(64);
        entity.HasOne(export => export.OwnerUser)
            .WithMany(user => user.OwnerDataExports)
            .HasForeignKey(export => export.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
