using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Sync;
using WarcraftArchive.Api.Domain.Sync;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class MediaService : IMediaService
{
    private readonly AppDbContext _context;
    private readonly IProviderHttpClient _httpClient;
    private readonly IMediaStorage _storage;
    private readonly MediaStorageSettings _storageSettings;
    private readonly SyncSettings _syncSettings;
    private readonly TimeProvider _timeProvider;

    public MediaService(
        AppDbContext context,
        IProviderHttpClient httpClient,
        IMediaStorage storage,
        IOptions<MediaStorageSettings> storageSettings,
        IOptions<SyncSettings> syncSettings,
        TimeProvider timeProvider)
    {
        _context = context;
        _httpClient = httpClient;
        _storage = storage;
        _storageSettings = storageSettings.Value;
        _syncSettings = syncSettings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<(MediaIngestResponse? Response, string? Error)> IngestAsync(
        Guid ownerUserId,
        Guid assetId,
        CancellationToken cancellationToken = default)
    {
        var claimed = await TryClaimAsync(assetId, ownerUserId, pendingOnly: false, cancellationToken);
        if (!claimed)
        {
            var exists = await _context.MediaAssets.AnyAsync(asset => asset.Id == assetId
                && asset.SourceRecord.OwnerUserId == ownerUserId, cancellationToken);
            return (null, exists ? "media_busy" : "not_found");
        }

        _context.ChangeTracker.Clear();
        return await ProcessClaimedAsync(assetId, cancellationToken);
    }

    public async Task<int> ProcessPendingAsync(
        int take,
        CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        var ids = await _context.MediaAssets.AsNoTracking()
            .Where(asset => (asset.Status == "pending"
                || (asset.Status == "failed" && asset.NextAttemptAt != null))
                && asset.SourceRecord.IsAvailable
                && asset.SourceRecord.ExpiresAt > now
                && (asset.NextAttemptAt == null || asset.NextAttemptAt <= now)
                && (asset.LeaseExpiresAt == null || asset.LeaseExpiresAt <= now))
            .OrderBy(asset => asset.NextAttemptAt)
            .ThenBy(asset => asset.CreatedAt)
            .Take(Math.Clamp(take, 1, 100))
            .Select(asset => asset.Id)
            .ToListAsync(cancellationToken);

        var processed = 0;
        foreach (var id in ids)
        {
            if (!await TryClaimAsync(id, null, pendingOnly: true, cancellationToken)) continue;
            _context.ChangeTracker.Clear();
            await ProcessClaimedAsync(id, cancellationToken);
            processed++;
        }
        return processed;
    }

    public async Task<MediaFileDescriptor?> GetFileAsync(
        Guid ownerUserId,
        Guid assetId,
        CancellationToken cancellationToken = default)
    {
        var asset = await _context.MediaAssets.AsNoTracking()
            .Include(candidate => candidate.SourceRecord)
            .Include(candidate => candidate.MediaBlob)
            .FirstOrDefaultAsync(candidate => candidate.Id == assetId
                && candidate.SourceRecord.OwnerUserId == ownerUserId
                && candidate.SourceRecord.IsAvailable, cancellationToken);
        if (asset?.MediaBlob == null || asset.Status != "ready") return null;
        if (asset.ExpiresAt <= UtcNow()) return null;
        var path = _storage.ResolvePath(asset.MediaBlob.StorageKey);
        if (!File.Exists(path)) return null;
        return new MediaFileDescriptor(
            path,
            asset.MediaBlob.ContentType,
            asset.MediaBlob.ByteLength,
            asset.MediaBlob.ContentHash,
            asset.FetchedAt,
            asset.ExpiresAt);
    }

    public async Task<int> RemoveOrphanedBlobsAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = UtcNow().Subtract(TimeSpan.FromHours(1));
        var orphaned = await _context.MediaBlobs
            .Where(blob => blob.CreatedAt <= cutoff && !blob.Assets.Any())
            .ToListAsync(cancellationToken);
        var removedDatabaseRows = 0;
        foreach (var blob in orphaned)
        {
            var path = _storage.ResolvePath(blob.StorageKey);
            if (File.Exists(path)) File.Delete(path);
            _context.MediaBlobs.Remove(blob);
            removedDatabaseRows++;
        }
        if (removedDatabaseRows > 0)
            await _context.SaveChangesAsync(cancellationToken);

        var referencedKeys = (await _context.MediaBlobs.AsNoTracking()
            .Where(blob => blob.Assets.Any())
            .Select(blob => blob.StorageKey)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var characterImageKeys = await _context.Characters.AsNoTracking()
            .Where(character => character.ImageStorageKey != null)
            .Select(character => character.ImageStorageKey!)
            .ToListAsync(cancellationToken);
        var catalogImageKeys = await _context.CatalogEntries.AsNoTracking()
            .Where(entry => entry.LocalImageStorageKey != null)
            .Select(entry => entry.LocalImageStorageKey!)
            .ToListAsync(cancellationToken);
        referencedKeys.UnionWith(characterImageKeys);
        referencedKeys.UnionWith(catalogImageKeys);
        var removedFiles = await _storage.RemoveOrphansAsync(
            referencedKeys, TimeSpan.FromHours(1), cancellationToken);
        return removedDatabaseRows + removedFiles;
    }

    private async Task<bool> TryClaimAsync(
        Guid assetId,
        Guid? ownerUserId,
        bool pendingOnly,
        CancellationToken cancellationToken)
    {
        var now = UtcNow();
        var query = _context.MediaAssets.Where(asset => asset.Id == assetId
            && (asset.LeaseExpiresAt == null || asset.LeaseExpiresAt <= now));
        if (ownerUserId.HasValue)
            query = query.Where(asset => asset.SourceRecord.OwnerUserId == ownerUserId.Value);
        if (pendingOnly)
            query = query.Where(asset => asset.Status == "pending" || asset.Status == "failed");
        return await query.ExecuteUpdateAsync(setters => setters
            .SetProperty(asset => asset.LeaseExpiresAt,
                now.AddMinutes(Math.Max(1, _syncSettings.LeaseMinutes))), cancellationToken) > 0;
    }

    private async Task<(MediaIngestResponse? Response, string? Error)> ProcessClaimedAsync(
        Guid assetId,
        CancellationToken cancellationToken)
    {
        var asset = await _context.MediaAssets
            .Include(candidate => candidate.SourceRecord)
            .FirstOrDefaultAsync(candidate => candidate.Id == assetId, cancellationToken);
        if (asset == null) return (null, "not_found");

        asset.AttemptCount++;
        try
        {
            if (!Uri.TryCreate(asset.SourceUrl, UriKind.Absolute, out var sourceUri)
                || sourceUri.Scheme != Uri.UriSchemeHttps)
                return await FailAsync(asset, "media_url_not_allowed", retryable: false, cancellationToken: cancellationToken);

            var result = await _httpClient.GetAsync(
                asset.SourceRecord.SourceProvider,
                sourceUri,
                asset.ETag,
                asset.LastModifiedAt,
                cancellationToken);
            if (result.IsNotModified)
            {
                if (!asset.MediaBlobId.HasValue)
                    return await FailAsync(asset, "media_not_modified_without_blob", retryable: false, cancellationToken: cancellationToken);
                var now = UtcNow();
                asset.Status = "ready";
                asset.FetchedAt = now;
                asset.ExpiresAt = GetMediaExpiry(now);
                asset.ETag = result.ETag ?? asset.ETag;
                asset.LastModifiedAt = result.LastModified?.UtcDateTime ?? asset.LastModifiedAt;
                asset.ErrorCode = null;
                asset.NextAttemptAt = null;
                asset.LeaseExpiresAt = null;
                asset.UpdatedAt = now;
                await _context.SaveChangesAsync(cancellationToken);
                return (ToResponse(asset), null);
            }
            if (!result.IsSuccess || result.Body == null || string.IsNullOrWhiteSpace(result.ContentType))
                return await FailAsync(
                    asset,
                    result.ErrorCode ?? result.FailureKind ?? "media_provider_unavailable",
                    result.RetryAfter,
                    IsRetryable(result.FailureKind),
                    cancellationToken);

            await using var content = new MemoryStream(result.Body, writable: false);
            var stored = await _storage.PutAsync(content, result.ContentType, _storageSettings.MaxBytes, cancellationToken);
            if (!stored.Success)
                return await FailAsync(asset, stored.ErrorCode ?? "media_storage_failed", retryable: false, cancellationToken: cancellationToken);

            var nowSuccess = UtcNow();
            var blob = await _context.MediaBlobs.FirstOrDefaultAsync(
                candidate => candidate.ContentHash == stored.ContentHash, cancellationToken);
            if (blob == null)
            {
                blob = new MediaBlob
                {
                    ContentHash = stored.ContentHash!,
                    StorageKey = stored.StorageKey!,
                    ContentType = stored.ContentType!,
                    ByteLength = stored.ByteLength,
                    CreatedAt = nowSuccess,
                    UpdatedAt = nowSuccess,
                };
                _context.MediaBlobs.Add(blob);
            }
            else
            {
                blob.UpdatedAt = nowSuccess;
            }

            asset.MediaBlob = blob;
            asset.ContentHash = blob.ContentHash;
            asset.StorageKey = blob.StorageKey;
            asset.ContentType = blob.ContentType;
            asset.ByteLength = blob.ByteLength;
            asset.FetchedAt = nowSuccess;
            asset.ExpiresAt = GetMediaExpiry(nowSuccess);
            asset.ETag = result.ETag;
            asset.LastModifiedAt = result.LastModified?.UtcDateTime;
            asset.Status = "ready";
            asset.ErrorCode = null;
            asset.NextAttemptAt = null;
            asset.LeaseExpiresAt = null;
            asset.UpdatedAt = nowSuccess;
            await _context.SaveChangesAsync(cancellationToken);
            return (ToResponse(asset), null);
        }
        catch (OperationCanceledException)
        {
            await ReleaseLeaseAsync(asset.Id);
            throw;
        }
        catch
        {
            return await FailAsync(asset, "media_internal_error", retryable: false, cancellationToken: CancellationToken.None);
        }
    }

    private async Task<(MediaIngestResponse? Response, string? Error)> FailAsync(
        MediaAsset asset,
        string error,
        TimeSpan? retryAfter = null,
        bool retryable = false,
        CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        asset.Status = "failed";
        asset.ErrorCode = error;
        asset.NextAttemptAt = retryable
            ? now.Add(retryAfter ?? TimeSpan.FromMinutes(5))
            : null;
        asset.LeaseExpiresAt = null;
        asset.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);
        return (null, error);
    }

    private async Task ReleaseLeaseAsync(Guid assetId)
    {
        await _context.MediaAssets
            .Where(asset => asset.Id == assetId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(asset => asset.LeaseExpiresAt, (DateTime?)null));
    }

    private DateTime GetMediaExpiry(DateTime now) => now.AddDays(Math.Max(1, _syncSettings.RetentionDays));

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private static bool IsRetryable(string? failureKind) => failureKind is
        SyncFailureKinds.RateLimited
        or SyncFailureKinds.Timeout
        or SyncFailureKinds.ServerError
        or SyncFailureKinds.ProviderUnavailable;

    private static MediaIngestResponse ToResponse(MediaAsset asset) => new(
        asset.Id,
        asset.Status,
        asset.ContentType,
        asset.ByteLength,
        asset.FetchedAt,
        asset.ExpiresAt);
}
