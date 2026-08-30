using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Entities.Integrations;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Entities.Catalog;
using WarcraftArchive.Api.Domain.Entities.Goals;
using WarcraftArchive.Api.Domain.Entities.Mounts;
using WarcraftArchive.Api.Domain.Entities.Reputation;
using WarcraftArchive.Api.Domain.Entities.Addon;
using WarcraftArchive.Api.Domain.Entities.Appearance;
using WarcraftArchive.Api.Domain.Entities.Hubs;

namespace WarcraftArchive.Api.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
        ChangeTracker.LazyLoadingEnabled = false;
    }

    public DbSet<User> Users { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<Warband> Warbands { get; set; }
    public DbSet<UserMotive> UserMotives { get; set; }
    public DbSet<Character> Characters { get; set; }
    public DbSet<Content> Contents { get; set; }
    public DbSet<Tracking> Trackings { get; set; }
    public DbSet<HouseholdConnection> HouseholdConnections { get; set; }
    public DbSet<HouseholdAuthorizationCode> HouseholdAuthorizationCodes { get; set; }
    public DbSet<HouseholdAccessToken> HouseholdAccessTokens { get; set; }
    public DbSet<HouseholdRefreshToken> HouseholdRefreshTokens { get; set; }
    public DbSet<SourceRecord> SourceRecords { get; set; }
    public DbSet<SyncRun> SyncRuns { get; set; }
    public DbSet<SyncCursor> SyncCursors { get; set; }
    public DbSet<MediaAsset> MediaAssets { get; set; }
    public DbSet<MediaBlob> MediaBlobs { get; set; }
    public DbSet<SourceRecordRevision> SourceRecordRevisions { get; set; }
    public DbSet<SyncSchedule> SyncSchedules { get; set; }
    public DbSet<OwnerDataExport> OwnerDataExports { get; set; }
    public DbSet<BattleNetConnection> BattleNetConnections { get; set; }
    public DbSet<BattleNetOAuthState> BattleNetOAuthStates { get; set; }
    public DbSet<WowAccount> WowAccounts { get; set; }
    public DbSet<ExternalIdentity> ExternalIdentities { get; set; }
    public DbSet<CatalogEntry> CatalogEntries { get; set; }
    public DbSet<CatalogEntryRevision> CatalogEntryRevisions { get; set; }
    public DbSet<Goal> Goals { get; set; }
    public DbSet<GoalStep> GoalSteps { get; set; }
    public DbSet<Requirement> Requirements { get; set; }
    public DbSet<Activity> Activities { get; set; }
    public DbSet<ActivityCompletion> ActivityCompletions { get; set; }
    public DbSet<ResetRule> ResetRules { get; set; }
    public DbSet<Mount> Mounts { get; set; }
    public DbSet<MountSource> MountSources { get; set; }
    public DbSet<MountRequirement> MountRequirements { get; set; }
    public DbSet<MountOwnership> MountOwnerships { get; set; }
    public DbSet<Attempt> Attempts { get; set; }
    public DbSet<MountCollectionRecord> MountCollectionRecords { get; set; }
    public DbSet<Faction> Factions { get; set; }
    public DbSet<ReputationTrack> ReputationTracks { get; set; }
    public DbSet<ReputationProgress> ReputationProgress { get; set; }
    public DbSet<ReputationSource> ReputationSources { get; set; }
    public DbSet<ReputationReward> ReputationRewards { get; set; }
    public DbSet<AddonImport> AddonImports { get; set; }
    public DbSet<AddonObservation> AddonObservations { get; set; }
    public DbSet<AppearanceSet> AppearanceSets { get; set; }
    public DbSet<Appearance> Appearances { get; set; }
    public DbSet<AppearanceSource> AppearanceSources { get; set; }
    public DbSet<AppearanceOwnership> AppearanceOwnerships { get; set; }
    public DbSet<CharacterHub> CharacterHubs { get; set; }
    public DbSet<HubBuilding> HubBuildings { get; set; }
    public DbSet<HubMission> HubMissions { get; set; }
    public DbSet<HubWorkOrder> HubWorkOrders { get; set; }
    public DbSet<HubChampion> HubChampions { get; set; }
    public DbSet<HubAdvancement> HubAdvancements { get; set; }

    public override int SaveChanges() { UpdateTimestamps(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) { UpdateTimestamps(); return base.SaveChangesAsync(cancellationToken); }

    private void UpdateTimestamps()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added)
            {
                switch (entry.Entity)
                {
                    case User u: u.CreatedAt = now; u.UpdatedAt = now; break;
                    case Character c: c.CreatedAt = now; c.UpdatedAt = now; break;
                    case Content co: co.CreatedAt = now; co.UpdatedAt = now; break;
                    case Tracking t: t.CreatedAt = now; t.UpdatedAt = now; break;
                    case RefreshToken rt: rt.CreatedAt = now; break;
                    case Warband wb: wb.CreatedAt = now; wb.UpdatedAt = now; break;
                    case UserMotive um: um.CreatedAt = now; um.UpdatedAt = now; break;
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                switch (entry.Entity)
                {
                    case User u: u.UpdatedAt = now; entry.Property(nameof(User.CreatedAt)).IsModified = false; break;
                    case Character c: c.UpdatedAt = now; entry.Property(nameof(Character.CreatedAt)).IsModified = false; break;
                    case Content co: co.UpdatedAt = now; entry.Property(nameof(Content.CreatedAt)).IsModified = false; break;
                    case Tracking t: t.UpdatedAt = now; entry.Property(nameof(Tracking.CreatedAt)).IsModified = false; break;
                    case Warband wb: wb.UpdatedAt = now; entry.Property(nameof(Warband.CreatedAt)).IsModified = false; break;
                    case UserMotive um: um.UpdatedAt = now; entry.Property(nameof(UserMotive.CreatedAt)).IsModified = false; break;
                }
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
