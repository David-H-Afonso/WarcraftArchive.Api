using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Integrations;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class BattleNetOAuthStateConfiguration : IEntityTypeConfiguration<BattleNetOAuthState>
{
    public void Configure(EntityTypeBuilder<BattleNetOAuthState> entity)
    {
        entity.HasKey(state => state.Id);
        entity.HasIndex(state => state.StateHash).IsUnique();
        entity.HasIndex(state => new { state.UserId, state.ExpiresAt });
        entity.Property(state => state.StateHash).IsRequired().HasMaxLength(64);
        entity.Property(state => state.CodeVerifierProtected).IsRequired().HasMaxLength(4000);
        entity.Property(state => state.RedirectUri).IsRequired().HasMaxLength(2048);
    }
}
