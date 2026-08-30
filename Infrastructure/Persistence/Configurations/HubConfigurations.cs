using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Hubs;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class CharacterHubConfiguration : IEntityTypeConfiguration<CharacterHub>
{
    public void Configure(EntityTypeBuilder<CharacterHub> entity)
    {
        entity.HasKey(hub => hub.Id);
        entity.HasIndex(hub => new { hub.OwnerUserId, hub.CharacterId, hub.HubType }).IsUnique();
        entity.Property(hub => hub.HubType).IsRequired().HasMaxLength(30);
        entity.HasOne(hub => hub.Character).WithMany().HasForeignKey(hub => hub.CharacterId).OnDelete(DeleteBehavior.Cascade);
        entity.HasMany(hub => hub.Buildings).WithOne(building => building.CharacterHub).HasForeignKey(building => building.CharacterHubId).OnDelete(DeleteBehavior.Cascade);
        entity.HasMany(hub => hub.Missions).WithOne(mission => mission.CharacterHub).HasForeignKey(mission => mission.CharacterHubId).OnDelete(DeleteBehavior.Cascade);
        entity.HasMany(hub => hub.WorkOrders).WithOne(order => order.CharacterHub).HasForeignKey(order => order.CharacterHubId).OnDelete(DeleteBehavior.Cascade);
        entity.HasMany(hub => hub.Champions).WithOne(champion => champion.CharacterHub).HasForeignKey(champion => champion.CharacterHubId).OnDelete(DeleteBehavior.Cascade);
        entity.HasMany(hub => hub.Advancements).WithOne(advancement => advancement.CharacterHub).HasForeignKey(advancement => advancement.CharacterHubId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class HubBuildingConfiguration : IEntityTypeConfiguration<HubBuilding>
{
    public void Configure(EntityTypeBuilder<HubBuilding> entity) { entity.HasKey(building => building.Id); entity.HasIndex(building => new { building.CharacterHubId, building.BuildingType }).IsUnique(); entity.Property(building => building.BuildingType).IsRequired().HasMaxLength(50); entity.Property(building => building.Name).IsRequired().HasMaxLength(200); }
}

public sealed class HubMissionConfiguration : IEntityTypeConfiguration<HubMission>
{
    public void Configure(EntityTypeBuilder<HubMission> entity) { entity.HasKey(mission => mission.Id); entity.HasIndex(mission => new { mission.CharacterHubId, mission.ExternalId }).IsUnique(); entity.Property(mission => mission.ExternalId).IsRequired().HasMaxLength(200); entity.Property(mission => mission.Name).IsRequired().HasMaxLength(300); entity.Property(mission => mission.Status).IsRequired().HasMaxLength(30); }
}

public sealed class HubWorkOrderConfiguration : IEntityTypeConfiguration<HubWorkOrder>
{
    public void Configure(EntityTypeBuilder<HubWorkOrder> entity) { entity.HasKey(order => order.Id); entity.HasIndex(order => new { order.CharacterHubId, order.OrderType }).IsUnique(); entity.Property(order => order.OrderType).IsRequired().HasMaxLength(100); entity.Property(order => order.Status).IsRequired().HasMaxLength(30); }
}

public sealed class HubChampionConfiguration : IEntityTypeConfiguration<HubChampion>
{
    public void Configure(EntityTypeBuilder<HubChampion> entity) { entity.HasKey(champion => champion.Id); entity.HasIndex(champion => new { champion.CharacterHubId, champion.ExternalId }).IsUnique(); entity.Property(champion => champion.ExternalId).IsRequired().HasMaxLength(200); entity.Property(champion => champion.Name).IsRequired().HasMaxLength(200); entity.Property(champion => champion.Status).IsRequired().HasMaxLength(30); }
}

public sealed class HubAdvancementConfiguration : IEntityTypeConfiguration<HubAdvancement>
{
    public void Configure(EntityTypeBuilder<HubAdvancement> entity) { entity.HasKey(advancement => advancement.Id); entity.HasIndex(advancement => new { advancement.CharacterHubId, advancement.ExternalId }).IsUnique(); entity.Property(advancement => advancement.ExternalId).IsRequired().HasMaxLength(200); entity.Property(advancement => advancement.Name).IsRequired().HasMaxLength(300); }
}
