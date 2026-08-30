using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Reputation;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class FactionConfiguration : IEntityTypeConfiguration<Faction>
{
    public void Configure(EntityTypeBuilder<Faction> entity)
    {
        entity.HasKey(faction => faction.Id);
        entity.HasIndex(faction => new { faction.SourceProvider, faction.ExternalId, faction.Locale }).IsUnique();
        entity.Property(faction => faction.ExternalId).IsRequired().HasMaxLength(200);
        entity.Property(faction => faction.Name).IsRequired().HasMaxLength(300);
        entity.Property(faction => faction.IconUrl).HasMaxLength(2000);
        entity.Property(faction => faction.SourceProvider).IsRequired().HasMaxLength(50);
        entity.Property(faction => faction.Locale).IsRequired().HasMaxLength(20);
    }
}

public sealed class ReputationTrackConfiguration : IEntityTypeConfiguration<ReputationTrack>
{
    public void Configure(EntityTypeBuilder<ReputationTrack> entity)
    {
        entity.HasKey(track => track.Id);
        entity.HasIndex(track => new { track.OwnerUserId, track.FactionId, track.ScopeType, track.CharacterId }).IsUnique();
        entity.Property(track => track.ProgressType).IsRequired().HasMaxLength(30);
        entity.Property(track => track.ScopeType).IsRequired().HasMaxLength(30);
        entity.Property(track => track.Name).IsRequired().HasMaxLength(300);
        entity.HasOne(track => track.Faction).WithMany(faction => faction.Tracks).HasForeignKey(track => track.FactionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReputationProgressConfiguration : IEntityTypeConfiguration<ReputationProgress>
{
    public void Configure(EntityTypeBuilder<ReputationProgress> entity)
    {
        entity.HasKey(progress => progress.Id);
        entity.HasIndex(progress => new { progress.ReputationTrackId, progress.ObservedAt });
        entity.Property(progress => progress.Source).IsRequired().HasMaxLength(30);
        entity.Property(progress => progress.Note).HasMaxLength(1000);
        entity.HasOne(progress => progress.ReputationTrack).WithMany(track => track.Progress).HasForeignKey(progress => progress.ReputationTrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReputationSourceConfiguration : IEntityTypeConfiguration<ReputationSource>
{
    public void Configure(EntityTypeBuilder<ReputationSource> entity)
    {
        entity.HasKey(source => source.Id);
        entity.HasIndex(source => new { source.ReputationTrackId, source.Type, source.Name }).IsUnique();
        entity.Property(source => source.Type).IsRequired().HasMaxLength(30);
        entity.Property(source => source.Name).IsRequired().HasMaxLength(300);
        entity.HasOne(source => source.ReputationTrack).WithMany(track => track.Sources).HasForeignKey(source => source.ReputationTrackId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReputationRewardConfiguration : IEntityTypeConfiguration<ReputationReward>
{
    public void Configure(EntityTypeBuilder<ReputationReward> entity)
    {
        entity.HasKey(reward => reward.Id);
        entity.HasIndex(reward => new { reward.ReputationTrackId, reward.RequiredLevel });
        entity.Property(reward => reward.RewardType).IsRequired().HasMaxLength(30);
        entity.Property(reward => reward.Name).IsRequired().HasMaxLength(300);
        entity.HasOne(reward => reward.ReputationTrack).WithMany(track => track.Rewards).HasForeignKey(reward => reward.ReputationTrackId).OnDelete(DeleteBehavior.Cascade);
    }
}
