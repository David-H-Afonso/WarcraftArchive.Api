using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IAddonImportService
{
    Task<(AddonImportResponse? Response, string? Error)> ImportAsync(Guid ownerUserId, AddonImportRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AddonImportSummaryResponse>> GetImportsAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
}
