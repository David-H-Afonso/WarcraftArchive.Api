using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class BattleNetConnectionConfiguration : IEntityTypeConfiguration<BattleNetConnection>
{
    public void Configure(EntityTypeBuilder<BattleNetConnection> entity)
    {
        entity.HasKey(connection => connection.Id);
        entity.HasIndex(connection => connection.UserId).IsUnique();
        entity.HasIndex(connection => new { connection.BattleNetAccountId, connection.Region }).IsUnique();
        entity.Property(connection => connection.BattleNetAccountId).IsRequired().HasMaxLength(200);
        entity.Property(connection => connection.BattleTag).HasMaxLength(200);
        entity.Property(connection => connection.Region).IsRequired().HasMaxLength(20);
        entity.Property(connection => connection.Locale).IsRequired().HasMaxLength(20);
        entity.Property(connection => connection.GrantedScopes).IsRequired().HasMaxLength(200);
        entity.Property(connection => connection.Status).IsRequired().HasMaxLength(30);
        entity.Property(connection => connection.AccessTokenProtected).HasMaxLength(4000);
        entity.Property(connection => connection.RefreshTokenProtected).HasMaxLength(4000);
        entity.Property(connection => connection.LastErrorCode).HasMaxLength(100);
        entity.Property(connection => connection.SelectedRealmsJson).HasMaxLength(4000);
        entity.HasOne(connection => connection.User)
            .WithMany(user => user.BattleNetConnections)
            .HasForeignKey(connection => connection.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
