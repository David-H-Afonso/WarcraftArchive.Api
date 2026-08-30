using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Appearance;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class AppearanceSetConfiguration : IEntityTypeConfiguration<AppearanceSet>
{
    public void Configure(EntityTypeBuilder<AppearanceSet> entity)
    {
        entity.HasKey(set => set.Id);
        entity.HasIndex(set => set.ExternalId).IsUnique();
        entity.Property(set => set.ExternalId).IsRequired().HasMaxLength(200);
        entity.Property(set => set.Name).IsRequired().HasMaxLength(300);
        entity.Property(set => set.Expansion).HasMaxLength(100);
        entity.Property(set => set.ClassRestriction).HasMaxLength(100);
    }
}

public sealed class AppearanceConfiguration : IEntityTypeConfiguration<Appearance>
{
    public void Configure(EntityTypeBuilder<Appearance> entity)
    {
        entity.HasKey(appearance => appearance.Id);
        entity.HasIndex(appearance => new { appearance.AppearanceSetId, appearance.ExternalId }).IsUnique();
        entity.Property(appearance => appearance.ExternalId).IsRequired().HasMaxLength(200);
        entity.Property(appearance => appearance.Name).IsRequired().HasMaxLength(300);
        entity.Property(appearance => appearance.Slot).IsRequired().HasMaxLength(50);
        entity.Property(appearance => appearance.ArmorOrWeaponType).HasMaxLength(100);
        entity.Property(appearance => appearance.ClassRestriction).HasMaxLength(100);
        entity.Property(appearance => appearance.SpecRestriction).HasMaxLength(100);
        entity.Property(appearance => appearance.RaceRestriction).HasMaxLength(100);
        entity.Property(appearance => appearance.IconUrl).HasMaxLength(2000);
        entity.HasOne(appearance => appearance.AppearanceSet).WithMany(set => set.Appearances).HasForeignKey(appearance => appearance.AppearanceSetId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AppearanceSourceConfiguration : IEntityTypeConfiguration<AppearanceSource>
{
    public void Configure(EntityTypeBuilder<AppearanceSource> entity)
    {
        entity.HasKey(source => source.Id);
        entity.HasIndex(source => new { source.AppearanceId, source.SourceType, source.ItemExternalId, source.Difficulty });
        entity.Property(source => source.SourceType).IsRequired().HasMaxLength(30);
        entity.Property(source => source.Name).IsRequired().HasMaxLength(300);
        entity.Property(source => source.ItemExternalId).HasMaxLength(200);
        entity.Property(source => source.Difficulty).HasMaxLength(50);
        entity.Property(source => source.BossName).HasMaxLength(200);
        entity.HasOne(source => source.Appearance).WithMany(appearance => appearance.Sources).HasForeignKey(source => source.AppearanceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AppearanceOwnershipConfiguration : IEntityTypeConfiguration<AppearanceOwnership>
{
    public void Configure(EntityTypeBuilder<AppearanceOwnership> entity)
    {
        entity.HasKey(ownership => ownership.Id);
        entity.HasIndex(ownership => new { ownership.OwnerUserId, ownership.AppearanceId, ownership.CharacterId, ownership.Source }).IsUnique();
        entity.Property(ownership => ownership.Source).IsRequired().HasMaxLength(30);
        entity.HasOne(ownership => ownership.Appearance).WithMany(appearance => appearance.Ownerships).HasForeignKey(ownership => ownership.AppearanceId).OnDelete(DeleteBehavior.Cascade);
    }
}
