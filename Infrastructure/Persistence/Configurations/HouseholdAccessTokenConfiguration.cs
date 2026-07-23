using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class HouseholdAccessTokenConfiguration : IEntityTypeConfiguration<HouseholdAccessToken>
{
    public void Configure(EntityTypeBuilder<HouseholdAccessToken> entity)
    {
        entity.HasKey(token => token.Id);
        entity.HasIndex(token => token.TokenHash).IsUnique();
        entity.HasIndex(token => token.ConnectionId);
        entity.HasIndex(token => token.FamilyId);
        entity.Property(token => token.TokenHash).IsRequired().HasMaxLength(64);
        entity.HasOne(token => token.Connection)
            .WithMany(connection => connection.AccessTokens)
            .HasForeignKey(token => token.ConnectionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
