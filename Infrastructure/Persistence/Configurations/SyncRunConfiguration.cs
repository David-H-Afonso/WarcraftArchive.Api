using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    public void Configure(EntityTypeBuilder<SyncRun> entity)
    {
        entity.HasKey(run => run.Id);
        entity.HasIndex(run => new { run.OwnerUserId, run.StartedAt });
        entity.HasIndex(run => new { run.SourceProvider, run.SyncType, run.StartedAt });
        entity.HasIndex(run => new { run.ScopeKey, run.SourceProvider, run.SyncType, run.TargetKey })
            .IsUnique()
            .HasFilter("\"Status\" IN ('queued', 'running')");
        entity.Property(run => run.ScopeKey).IsRequired().HasMaxLength(100);
        entity.Property(run => run.SourceProvider).IsRequired().HasMaxLength(50);
        entity.Property(run => run.SyncType).IsRequired().HasMaxLength(100);
        entity.Property(run => run.Status).IsRequired().HasMaxLength(30);
        entity.Property(run => run.ProviderScenario).HasMaxLength(50);
        entity.Property(run => run.TargetKind).IsRequired().HasMaxLength(30);
        entity.Property(run => run.TargetEntityType).HasMaxLength(100);
        entity.Property(run => run.TargetEntityId).HasMaxLength(200);
        entity.Property(run => run.TargetKey).IsRequired().HasMaxLength(200);
        entity.Property(run => run.Trigger).IsRequired().HasMaxLength(30);
        entity.Property(run => run.FailureKind).HasMaxLength(50);
        entity.Property(run => run.ErrorCode).HasMaxLength(100);
        entity.HasOne(run => run.OwnerUser)
            .WithMany(user => user.SyncRuns)
            .HasForeignKey(run => run.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
