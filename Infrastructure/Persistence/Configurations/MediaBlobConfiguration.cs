using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class MediaBlobConfiguration : IEntityTypeConfiguration<MediaBlob>
{
    public void Configure(EntityTypeBuilder<MediaBlob> entity)
    {
        entity.HasKey(blob => blob.Id);
        entity.HasIndex(blob => blob.ContentHash).IsUnique();
        entity.Property(blob => blob.ContentHash).IsRequired().HasMaxLength(64);
        entity.Property(blob => blob.StorageKey).IsRequired().HasMaxLength(500);
        entity.Property(blob => blob.ContentType).IsRequired().HasMaxLength(200);
    }
}
