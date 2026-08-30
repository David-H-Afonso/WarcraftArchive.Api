using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class SourceRecordConfiguration : IEntityTypeConfiguration<SourceRecord>
{
    public void Configure(EntityTypeBuilder<SourceRecord> entity)
    {
        entity.HasKey(record => record.Id);
        entity.HasIndex(record => new
        {
            record.ScopeKey,
            record.SourceProvider,
            record.SyncType,
            record.TargetKey,
            record.SourceEntityType,
            record.SourceEntityId,
            record.Namespace,
            record.Locale,
        }).IsUnique();
        entity.HasIndex(record => new { record.OwnerUserId, record.SourceProvider, record.SourceEntityType });
        entity.HasIndex(record => new { record.SourceProvider, record.SourceEntityType, record.ExpiresAt });
        entity.HasIndex(record => new { record.OwnerUserId, record.SourceProvider, record.SyncType, record.TargetKey });
        entity.Property(record => record.ScopeKey).IsRequired().HasMaxLength(100);
        entity.Property(record => record.SourceProvider).IsRequired().HasMaxLength(50);
        entity.Property(record => record.SyncType).IsRequired().HasMaxLength(100);
        entity.Property(record => record.TargetKey).IsRequired().HasMaxLength(200);
        entity.Property(record => record.SourceEntityType).IsRequired().HasMaxLength(100);
        entity.Property(record => record.SourceEntityId).IsRequired().HasMaxLength(200);
        entity.Property(record => record.SourceUrl).HasMaxLength(2000);
        entity.Property(record => record.Namespace).IsRequired().HasMaxLength(100);
        entity.Property(record => record.Locale).IsRequired().HasMaxLength(20);
        entity.Property(record => record.GameBuild).HasMaxLength(50);
        entity.Property(record => record.PayloadHash).IsRequired().HasMaxLength(64);
        entity.Property(record => record.PayloadJson).IsRequired().HasColumnType("TEXT");
        entity.Property(record => record.CurrentRevisionNumber).IsRequired();
        entity.Property(record => record.ETag).HasMaxLength(500);
        entity.Property(record => record.LicenseOrPolicy).IsRequired().HasMaxLength(200);
        entity.HasOne(record => record.OwnerUser)
            .WithMany(user => user.SourceRecords)
            .HasForeignKey(record => record.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
