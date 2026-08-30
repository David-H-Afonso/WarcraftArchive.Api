using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Addon;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class AddonImportConfiguration : IEntityTypeConfiguration<AddonImport>
{
    public void Configure(EntityTypeBuilder<AddonImport> entity)
    {
        entity.HasKey(import => import.Id);
        entity.HasIndex(import => new { import.OwnerUserId, import.ImportFingerprint }).IsUnique();
        entity.HasIndex(import => new { import.OwnerUserId, import.CharacterExternalId, import.ImportedAt });
        entity.Property(import => import.ImportFingerprint).IsRequired().HasMaxLength(64);
        entity.Property(import => import.AddonVersion).IsRequired().HasMaxLength(50);
        entity.Property(import => import.Locale).IsRequired().HasMaxLength(20);
        entity.Property(import => import.CharacterExternalId).IsRequired().HasMaxLength(300);
        entity.Property(import => import.Status).IsRequired().HasMaxLength(30);
    }
}

public sealed class AddonObservationConfiguration : IEntityTypeConfiguration<AddonObservation>
{
    public void Configure(EntityTypeBuilder<AddonObservation> entity)
    {
        entity.HasKey(observation => observation.Id);
        entity.HasIndex(observation => new { observation.OwnerUserId, observation.EventType, observation.ExternalId, observation.ObservedAt });
        entity.Property(observation => observation.EventType).IsRequired().HasMaxLength(50);
        entity.Property(observation => observation.ExternalId).IsRequired().HasMaxLength(500);
        entity.Property(observation => observation.ValueJson).HasMaxLength(4000);
        entity.HasOne(observation => observation.AddonImport)
            .WithMany(import => import.Observations)
            .HasForeignKey(observation => observation.AddonImportId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
