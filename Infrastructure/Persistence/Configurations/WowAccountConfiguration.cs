using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class WowAccountConfiguration : IEntityTypeConfiguration<WowAccount>
{
    public void Configure(EntityTypeBuilder<WowAccount> entity)
    {
        entity.HasKey(account => account.Id);
        entity.HasIndex(account => new { account.ConnectionId, account.ExternalId }).IsUnique();
        entity.Property(account => account.ExternalId).IsRequired().HasMaxLength(200);
        entity.Property(account => account.Region).IsRequired().HasMaxLength(20);
        entity.Property(account => account.Status).IsRequired().HasMaxLength(30);
        entity.HasOne(account => account.Connection)
            .WithMany(connection => connection.WowAccounts)
            .HasForeignKey(account => account.ConnectionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
