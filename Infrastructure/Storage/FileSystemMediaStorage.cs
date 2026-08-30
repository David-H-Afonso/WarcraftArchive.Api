using System.Security.Cryptography;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;

namespace WarcraftArchive.Api.Infrastructure.Storage;

public sealed class FileSystemMediaStorage : IMediaStorage
{
    private static readonly IReadOnlyDictionary<string, string> AllowedTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = "png",
        ["image/jpeg"] = "jpg",
        ["image/gif"] = "gif",
        ["image/webp"] = "webp",
    };

    private readonly string _rootPath;

    public FileSystemMediaStorage(Microsoft.Extensions.Options.IOptions<MediaStorageSettings> settings)
    {
        _rootPath = Path.GetFullPath(settings.Value.RootPath);
        Directory.CreateDirectory(Path.Combine(_rootPath, "media", "tmp"));
        Directory.CreateDirectory(Path.Combine(_rootPath, "media", "sha256"));
    }

    public async Task<MediaStoreResult> PutAsync(
        Stream content,
        string contentType,
        int maxBytes,
        CancellationToken cancellationToken = default)
    {
        contentType = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        if (!AllowedTypes.ContainsKey(contentType))
            return new(false, null, null, null, 0, "media_type_not_allowed");

        var temporaryName = Path.Combine(_rootPath, "media", "tmp", $"{Guid.NewGuid():N}.tmp");
        try
        {
            string contentHash;
            string storageKey;
            long length;
            await using (var output = new FileStream(
                temporaryName,
                new FileStreamOptions
                {
                    Access = FileAccess.Write,
                    Mode = FileMode.CreateNew,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                    Share = FileShare.None,
                    BufferSize = 81920,
                }))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                var header = new byte[12];
                var headerLength = 0;
                long bytesWritten = 0;
                while (true)
                {
                    var read = await content.ReadAsync(buffer, cancellationToken);
                    if (read == 0) break;
                    bytesWritten += read;
                    if (bytesWritten > Math.Max(1, maxBytes))
                        return new(false, null, null, null, bytesWritten, "media_too_large");
                    if (headerLength < header.Length)
                    {
                        var copyLength = Math.Min(header.Length - headerLength, read);
                        Buffer.BlockCopy(buffer, 0, header, headerLength, copyLength);
                        headerLength += copyLength;
                    }
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
                await output.FlushAsync(cancellationToken);
                if (!HasExpectedSignature(contentType, header, headerLength))
                    return new(false, null, null, null, bytesWritten, "media_signature_invalid");
                contentHash = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                storageKey = $"media/sha256/{contentHash[..2]}/{contentHash[2..4]}/{contentHash}";
                length = bytesWritten;
            }

            var finalPath = ResolvePath(storageKey);
            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
            try
            {
                File.Move(temporaryName, finalPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(finalPath))
            {
                File.Delete(temporaryName);
            }
            return new(true, contentHash, storageKey, contentType, length, null);
        }
        finally
        {
            if (File.Exists(temporaryName))
                File.Delete(temporaryName);
        }
    }

    public string ResolvePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || Path.IsPathRooted(storageKey))
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        var normalized = storageKey.Replace('/', Path.DirectorySeparatorChar);
        if (normalized.Split(Path.DirectorySeparatorChar).Any(part => part == ".."))
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, normalized));
        var rootWithSeparator = _rootPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        return fullPath;
    }

    public async Task<int> RemoveOrphansAsync(
        IReadOnlySet<string> referencedStorageKeys,
        TimeSpan minimumAge,
        CancellationToken cancellationToken = default)
    {
        var mediaRoot = Path.Combine(_rootPath, "media", "sha256");
        if (!Directory.Exists(mediaRoot)) return 0;
        var removed = 0;
        foreach (var path in Directory.EnumerateFiles(mediaRoot, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(_rootPath, path).Replace(Path.DirectorySeparatorChar, '/');
            var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(path);
            if (!referencedStorageKeys.Contains(relative) && age >= minimumAge)
            {
                File.Delete(path);
                removed++;
            }
        }
        return await Task.FromResult(removed);
    }

    private static bool HasExpectedSignature(string contentType, byte[] header, int length) => contentType switch
    {
        "image/png" => length >= 8 && header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        "image/jpeg" => length >= 3 && header[0] == 0xff && header[1] == 0xd8 && header[2] == 0xff,
        "image/gif" => length >= 6 && (header[..6].SequenceEqual("GIF87a"u8.ToArray()) || header[..6].SequenceEqual("GIF89a"u8.ToArray())),
        "image/webp" => length >= 12 && header[..4].SequenceEqual("RIFF"u8.ToArray()) && header[8..12].SequenceEqual("WEBP"u8.ToArray()),
        _ => false,
    };
}
