using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Addon;
using WarcraftArchive.Api.Infrastructure.Persistence;

namespace WarcraftArchive.Api.Application.Services;

public sealed class AddonImportService : IAddonImportService
{
    private readonly AppDbContext _context;
    private readonly AddonSettings _settings;
    private readonly TimeProvider _timeProvider;

    public AddonImportService(AppDbContext context, IOptions<AddonSettings> settings, TimeProvider timeProvider)
    {
        _context = context;
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<(AddonImportResponse? Response, string? Error)> ImportAsync(Guid ownerUserId, AddonImportRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Payload) || Encoding.UTF8.GetByteCount(request.Payload) > Math.Max(1, _settings.MaxPayloadBytes)) return (null, "payload_too_large");
        AddonPayload? payload;
        try { payload = JsonSerializer.Deserialize<AddonPayload>(request.Payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return (null, "invalid_payload"); }
        if (payload == null || payload.SchemaVersion != _settings.CurrentSchemaVersion || payload.GameBuild < 1 || payload.GameBuild > _settings.MaxGameBuild || string.IsNullOrWhiteSpace(payload.AddonVersion) || string.IsNullOrWhiteSpace(payload.CharacterExternalId) || payload.Observations.Count > _settings.MaxObservations) return (null, "unsupported_payload_version");
        if (payload.Observations.Any(observation => string.IsNullOrWhiteSpace(observation.EventType) || observation.EventType.Length > 50 || string.IsNullOrWhiteSpace(observation.ExternalId) || observation.ExternalId.Length > 500)) return (null, "invalid_payload");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Payload))).ToLowerInvariant();
        var existing = await _context.AddonImports.FirstOrDefaultAsync(import => import.OwnerUserId == ownerUserId && import.ImportFingerprint == fingerprint, cancellationToken);
        if (existing != null) return (ToResponse(existing, true), null);
        var now = UtcNow();
        var import = new AddonImport { OwnerUserId = ownerUserId, ImportFingerprint = fingerprint, AddonVersion = payload.AddonVersion.Trim(), GameBuild = payload.GameBuild, Locale = payload.Locale?.Trim() ?? "enUS", CharacterExternalId = payload.CharacterExternalId.Trim(), ExportedAt = payload.ExportedAt.ToUniversalTime(), ImportedAt = now, EventCount = payload.Observations.Count, Status = "accepted" };
        foreach (var observation in payload.Observations)
            import.Observations.Add(new AddonObservation { AddonImport = import, OwnerUserId = ownerUserId, EventType = observation.EventType.Trim().ToLowerInvariant(), ExternalId = observation.ExternalId.Trim(), ValueJson = observation.Value?.GetRawText(), ObservedAt = observation.ObservedAt.ToUniversalTime(), CreatedAt = now });
        _context.AddonImports.Add(import);
        await _context.SaveChangesAsync(cancellationToken);
        return (ToResponse(import, false), null);
    }

    public async Task<IReadOnlyList<AddonImportSummaryResponse>> GetImportsAsync(Guid ownerUserId, CancellationToken cancellationToken = default) => await _context.AddonImports.AsNoTracking().Where(import => import.OwnerUserId == ownerUserId).OrderByDescending(import => import.ImportedAt).Take(50).Select(import => new AddonImportSummaryResponse(import.Id, import.AddonVersion, import.GameBuild, import.Locale, import.CharacterExternalId, import.EventCount, import.ExportedAt, import.ImportedAt, import.Status)).ToListAsync(cancellationToken);

    private AddonImportResponse ToResponse(AddonImport import, bool alreadyImported) => new(import.Id, import.Status, alreadyImported, import.CharacterExternalId, import.EventCount, import.ImportedAt);
    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private sealed record AddonPayload(string SchemaVersion, string AddonVersion, int GameBuild, string? Locale, string CharacterExternalId, DateTime ExportedAt, List<AddonObservationPayload> Observations);
    private sealed record AddonObservationPayload(string EventType, string ExternalId, DateTime ObservedAt, JsonElement? Value);
}
