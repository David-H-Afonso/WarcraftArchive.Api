using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class HouseholdAuthorizationCodeConfiguration : IEntityTypeConfiguration<HouseholdAuthorizationCode>
{
    public void Configure(EntityTypeBuilder<HouseholdAuthorizationCode> entity)
    {
        entity.HasKey(code => code.Id);
        entity.HasIndex(code => code.CodeHash).IsUnique();
        entity.HasIndex(code => code.ConnectionId);
        entity.Property(code => code.CodeHash).IsRequired().HasMaxLength(64);
        entity.Property(code => code.RedirectUri).IsRequired().HasMaxLength(2048);
        entity.Property(code => code.CodeChallenge).IsRequired().HasMaxLength(128);
        entity.HasOne(code => code.Connection)
            .WithMany(connection => connection.AuthorizationCodes)
            .HasForeignKey(code => code.ConnectionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
