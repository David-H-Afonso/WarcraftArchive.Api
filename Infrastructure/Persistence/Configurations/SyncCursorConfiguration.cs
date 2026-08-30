using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class SyncCursorConfiguration : IEntityTypeConfiguration<SyncCursor>
{
    public void Configure(EntityTypeBuilder<SyncCursor> entity)
    {
        entity.HasKey(cursor => cursor.Id);
        entity.HasIndex(cursor => new { cursor.ScopeKey, cursor.SourceProvider, cursor.SyncType, cursor.TargetKey }).IsUnique();
        entity.HasIndex(cursor => new { cursor.OwnerUserId, cursor.SourceProvider });
        entity.Property(cursor => cursor.ScopeKey).IsRequired().HasMaxLength(100);
        entity.Property(cursor => cursor.SourceProvider).IsRequired().HasMaxLength(50);
        entity.Property(cursor => cursor.SyncType).IsRequired().HasMaxLength(100);
        entity.Property(cursor => cursor.TargetKind).IsRequired().HasMaxLength(30);
        entity.Property(cursor => cursor.TargetEntityType).HasMaxLength(100);
        entity.Property(cursor => cursor.TargetEntityId).HasMaxLength(200);
        entity.Property(cursor => cursor.TargetKey).IsRequired().HasMaxLength(200);
        entity.Property(cursor => cursor.CursorValue).HasMaxLength(1000);
        entity.Property(cursor => cursor.ETag).HasMaxLength(500);
        entity.HasOne(cursor => cursor.OwnerUser)
            .WithMany(user => user.SyncCursors)
            .HasForeignKey(cursor => cursor.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
