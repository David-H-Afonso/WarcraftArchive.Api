using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Services;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Auth;
using WarcraftArchive.Api.Infrastructure.Persistence;
using Xunit;

namespace WarcraftArchive.Api.Tests;

public sealed class OperationsServiceTests
{
    [Fact]
    public async Task MetricsAreAggregated_AndBackupIsValidSqlite()
    {
        var root = Path.Combine(Path.GetTempPath(), $"warcraftarchive-ops-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var databasePath = Path.Combine(root, "source.db");
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={databasePath}").Options;
            await using (var seed = new AppDbContext(options))
            {
                await seed.Database.EnsureCreatedAsync();
                seed.Users.Add(new User { Email = "ops@example.test", UserName = "Ops", PasswordHash = "hash", IsActive = true });
                await seed.SaveChangesAsync();
            }
            BackupResponse backup;
            await using (var context = new AppDbContext(options))
            {
                var service = new OperationsService(context, Options.Create(new OperationsSettings { BackupDirectory = root, BackupRetentionCount = 2 }), TimeProvider.System);
                var metrics = await service.GetMetricsAsync();
                backup = (await service.CreateBackupAsync())!;
                Assert.Equal(1, metrics.Users);
            }
            Assert.NotNull(backup);
            Assert.True(File.Exists(Path.Combine(root, backup.FileName)));
            await using (var backupConnection = new SqliteConnection($"Data Source={Path.Combine(root, backup.FileName)}"))
            {
                await backupConnection.OpenAsync();
                await using var command = backupConnection.CreateCommand();
                command.CommandText = "PRAGMA quick_check";
                Assert.Equal("ok", (string?)await command.ExecuteScalarAsync());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
