using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class OperationsService : IOperationsService
{
    private readonly AppDbContext _context;
    private readonly OperationsSettings _settings;
    private readonly TimeProvider _timeProvider;

    public OperationsService(AppDbContext context, IOptions<OperationsSettings> settings, TimeProvider timeProvider)
    {
        _context = context;
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<BackupResponse?> CreateBackupAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetFullPath(_settings.BackupDirectory);
        Directory.CreateDirectory(directory);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var fileName = $"warcraftarchive-{now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.db";
        var path = Path.Combine(directory, fileName);
        var escapedPath = path.Replace("'", "''", StringComparison.Ordinal);
#pragma warning disable EF1002 // VACUUM INTO does not accept a parameterized SQLite file target; the path is escaped above.
        await _context.Database.ExecuteSqlRawAsync($"VACUUM INTO '{escapedPath}'", cancellationToken);
#pragma warning restore EF1002
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        foreach (var oldFile in Directory.EnumerateFiles(directory, "warcraftarchive-*.db").OrderByDescending(File.GetCreationTimeUtc).Skip(Math.Max(1, _settings.BackupRetentionCount)))
            File.Delete(oldFile);
        return new BackupResponse(fileName, bytes.LongLength, now, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    public async Task<OperationsMetricsResponse> GetMetricsAsync(CancellationToken cancellationToken = default) => new(
        await _context.Users.CountAsync(cancellationToken),
        await _context.Characters.CountAsync(cancellationToken),
        await _context.Trackings.CountAsync(cancellationToken),
        await _context.Trackings.CountAsync(tracking => tracking.Status != Domain.Enums.TrackingStatus.Finished, cancellationToken),
        await _context.CatalogEntries.CountAsync(cancellationToken),
        await _context.CatalogEntries.CountAsync(entry => entry.IsAvailable, cancellationToken),
        await _context.Mounts.CountAsync(cancellationToken),
        await _context.MountOwnerships.CountAsync(ownership => ownership.IsOwned, cancellationToken),
        await _context.ReputationTracks.CountAsync(cancellationToken),
        await _context.AddonImports.CountAsync(cancellationToken),
        await _context.SyncRuns.CountAsync(run => run.Status == "queued" || run.Status == "running", cancellationToken),
        await _context.SyncRuns.CountAsync(run => run.Status == "failed", cancellationToken),
        _timeProvider.GetUtcNow().UtcDateTime);
}
