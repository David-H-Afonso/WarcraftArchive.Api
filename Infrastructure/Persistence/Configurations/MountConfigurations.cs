using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Mounts;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class MountConfiguration : IEntityTypeConfiguration<Mount>
{
    public void Configure(EntityTypeBuilder<Mount> entity)
    {
        entity.HasKey(mount => mount.Id);
        entity.HasIndex(mount => mount.ExternalId).IsUnique();
        entity.Property(mount => mount.ExternalId).IsRequired().HasMaxLength(200);
        entity.Property(mount => mount.Name).IsRequired().HasMaxLength(300);
        entity.Property(mount => mount.Description).HasMaxLength(4000);
        entity.Property(mount => mount.IconUrl).HasMaxLength(2000);
    }
}

public sealed class MountSourceConfiguration : IEntityTypeConfiguration<MountSource>
{
    public void Configure(EntityTypeBuilder<MountSource> entity)
    {
        entity.HasKey(source => source.Id);
        entity.HasIndex(source => new { source.MountId, source.ExternalId });
        entity.Property(source => source.Type).IsRequired().HasMaxLength(30);
        entity.Property(source => source.Name).IsRequired().HasMaxLength(300);
        entity.Property(source => source.Description).HasMaxLength(2000);
        entity.Property(source => source.ExternalId).HasMaxLength(300);
        entity.Property(source => source.DropRateType).HasMaxLength(30);
        entity.Property(source => source.LicenseOrPolicy).HasMaxLength(200);
        entity.Property(source => source.ResetFrequency).HasMaxLength(30);
        entity.HasOne(source => source.Mount).WithMany(mount => mount.Sources).HasForeignKey(source => source.MountId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MountRequirementConfiguration : IEntityTypeConfiguration<MountRequirement>
{
    public void Configure(EntityTypeBuilder<MountRequirement> entity)
    {
        entity.HasKey(requirement => requirement.Id);
        entity.Property(requirement => requirement.Kind).IsRequired().HasMaxLength(30);
        entity.Property(requirement => requirement.Description).IsRequired().HasMaxLength(1000);
        entity.Property(requirement => requirement.ReferenceValue).HasMaxLength(500);
        entity.HasOne(requirement => requirement.MountSource).WithMany(source => source.Requirements).HasForeignKey(requirement => requirement.MountSourceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MountOwnershipConfiguration : IEntityTypeConfiguration<MountOwnership>
{
    public void Configure(EntityTypeBuilder<MountOwnership> entity)
    {
        entity.HasKey(ownership => ownership.Id);
        entity.HasIndex(ownership => new { ownership.OwnerUserId, ownership.MountId, ownership.CharacterId, ownership.Source }).IsUnique();
        entity.Property(ownership => ownership.Source).IsRequired().HasMaxLength(30);
        entity.HasOne(ownership => ownership.Mount).WithMany(mount => mount.Ownerships).HasForeignKey(ownership => ownership.MountId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AttemptConfiguration : IEntityTypeConfiguration<Attempt>
{
    public void Configure(EntityTypeBuilder<Attempt> entity)
    {
        entity.HasKey(attempt => attempt.Id);
        entity.HasIndex(attempt => new { attempt.OwnerUserId, attempt.MountSourceId, attempt.AttemptedAt });
        entity.Property(attempt => attempt.Source).IsRequired().HasMaxLength(30);
        entity.Property(attempt => attempt.Note).HasMaxLength(1000);
        entity.HasOne(attempt => attempt.MountSource).WithMany(source => source.Attempts).HasForeignKey(attempt => attempt.MountSourceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MountCollectionRecordConfiguration : IEntityTypeConfiguration<MountCollectionRecord>
{
    public void Configure(EntityTypeBuilder<MountCollectionRecord> entity)
    {
        entity.HasKey(record => record.Id);
        entity.HasIndex(record => new { record.OwnerUserId, record.ExternalId }).IsUnique();
        entity.Property(record => record.ExternalId).IsRequired().HasMaxLength(200);
        entity.HasIndex(record => record.ExpiresAt);
    }
}
