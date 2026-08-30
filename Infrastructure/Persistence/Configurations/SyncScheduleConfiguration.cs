using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class SyncScheduleConfiguration : IEntityTypeConfiguration<SyncSchedule>
{
    public void Configure(EntityTypeBuilder<SyncSchedule> entity)
    {
        entity.HasKey(schedule => schedule.Id);
        entity.HasIndex(schedule => new
        {
            schedule.OwnerUserId,
            schedule.SourceProvider,
            schedule.SyncType,
            schedule.TargetKey,
        }).IsUnique();
        entity.HasIndex(schedule => new { schedule.Enabled, schedule.NextRunAt });
        entity.Property(schedule => schedule.ScopeKey).IsRequired().HasMaxLength(100);
        entity.Property(schedule => schedule.SourceProvider).IsRequired().HasMaxLength(50);
        entity.Property(schedule => schedule.SyncType).IsRequired().HasMaxLength(100);
        entity.Property(schedule => schedule.TargetKind).IsRequired().HasMaxLength(30);
        entity.Property(schedule => schedule.TargetEntityType).HasMaxLength(100);
        entity.Property(schedule => schedule.TargetEntityId).HasMaxLength(200);
        entity.Property(schedule => schedule.TargetKey).IsRequired().HasMaxLength(200);
        entity.HasOne<User>()
            .WithMany(user => user.SyncSchedules)
            .HasForeignKey(schedule => schedule.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
