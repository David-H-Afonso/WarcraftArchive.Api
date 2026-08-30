using WarcraftArchive.Api.Domain.Entities.Integrations;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Domain.Entities.Auth;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsAdmin { get; set; } = false;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // Navigation
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public ICollection<Warband> Warbands { get; set; } = [];
    public ICollection<UserMotive> UserMotives { get; set; } = [];
    public ICollection<HouseholdConnection> HouseholdConnections { get; set; } = [];
    public ICollection<SourceRecord> SourceRecords { get; set; } = [];
    public ICollection<SyncRun> SyncRuns { get; set; } = [];
    public ICollection<SyncCursor> SyncCursors { get; set; } = [];
    public ICollection<SyncSchedule> SyncSchedules { get; set; } = [];
    public ICollection<OwnerDataExport> OwnerDataExports { get; set; } = [];
    public ICollection<BattleNetConnection> BattleNetConnections { get; set; } = [];
}
