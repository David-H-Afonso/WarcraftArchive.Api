using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class ExternalIdentityConfiguration : IEntityTypeConfiguration<ExternalIdentity>
{
    public void Configure(EntityTypeBuilder<ExternalIdentity> entity)
    {
        entity.HasKey(identity => identity.Id);
        entity.HasIndex(identity => new { identity.ConnectionId, identity.EntityType, identity.ExternalId }).IsUnique();
        entity.HasIndex(identity => identity.CharacterId).IsUnique();
        entity.Property(identity => identity.EntityType).IsRequired().HasMaxLength(50);
        entity.Property(identity => identity.ExternalId).IsRequired().HasMaxLength(1000);
        entity.Property(identity => identity.CanonicalUrl).HasMaxLength(2000);
        entity.Property(identity => identity.DisplayName).HasMaxLength(200);
        entity.Property(identity => identity.RealmSlug).HasMaxLength(200);
        entity.Property(identity => identity.Faction).HasMaxLength(100);
        entity.Property(identity => identity.ClassName).HasMaxLength(100);
        entity.Property(identity => identity.RaceName).HasMaxLength(100);
        entity.Property(identity => identity.Status).IsRequired().HasMaxLength(30);
        entity.HasOne(identity => identity.Connection)
            .WithMany(connection => connection.ExternalIdentities)
            .HasForeignKey(identity => identity.ConnectionId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne(identity => identity.WowAccount)
            .WithMany(account => account.ExternalIdentities)
            .HasForeignKey(identity => identity.WowAccountId)
            .OnDelete(DeleteBehavior.SetNull);
        entity.HasOne(identity => identity.Character)
            .WithOne(character => character.ExternalIdentity)
            .HasForeignKey<ExternalIdentity>(identity => identity.CharacterId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
