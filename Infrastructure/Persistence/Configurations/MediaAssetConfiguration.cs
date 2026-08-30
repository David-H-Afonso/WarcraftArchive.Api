using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> entity)
    {
        entity.HasKey(asset => asset.Id);
        entity.HasIndex(asset => new { asset.SourceRecordId, asset.SourceUrl }).IsUnique();
        entity.HasIndex(asset => asset.ContentHash);
        entity.HasIndex(asset => asset.ExpiresAt);
        entity.HasIndex(asset => asset.MediaBlobId);
        entity.Property(asset => asset.SourceUrl).IsRequired().HasMaxLength(2000);
        entity.Property(asset => asset.ContentHash).IsRequired().HasMaxLength(64);
        entity.Property(asset => asset.StorageKey).IsRequired().HasMaxLength(500);
        entity.Property(asset => asset.ContentType).IsRequired().HasMaxLength(200);
        entity.Property(asset => asset.ETag).HasMaxLength(500);
        entity.Property(asset => asset.Role).IsRequired().HasMaxLength(50);
        entity.Property(asset => asset.Status).IsRequired().HasMaxLength(30);
        entity.Property(asset => asset.ErrorCode).HasMaxLength(100);
        entity.HasOne(asset => asset.SourceRecord)
            .WithMany(record => record.MediaAssets)
            .HasForeignKey(asset => asset.SourceRecordId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne(asset => asset.MediaBlob)
            .WithMany(blob => blob.Assets)
            .HasForeignKey(asset => asset.MediaBlobId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
