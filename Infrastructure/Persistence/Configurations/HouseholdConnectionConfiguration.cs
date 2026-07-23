using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class HouseholdConnectionConfiguration : IEntityTypeConfiguration<HouseholdConnection>
{
    public void Configure(EntityTypeBuilder<HouseholdConnection> entity)
    {
        entity.HasKey(connection => connection.Id);
        entity.HasIndex(connection => connection.UserId);
        entity.HasIndex(connection => new { connection.UserId, connection.ClientId, connection.Status });
        entity.Property(connection => connection.ClientId).IsRequired().HasMaxLength(100);
        entity.Property(connection => connection.GrantedScopes).IsRequired().HasMaxLength(500);
        entity.Property(connection => connection.Status).IsRequired().HasMaxLength(20);
        entity.HasOne(connection => connection.User)
            .WithMany(user => user.HouseholdConnections)
            .HasForeignKey(connection => connection.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
