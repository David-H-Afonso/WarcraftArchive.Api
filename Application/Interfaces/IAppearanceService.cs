using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IAppearanceService
{
    Task<IReadOnlyList<AppearanceSetResponse>> GetSetsAsync(Guid ownerUserId, string? expansion = null, string? className = null, CancellationToken cancellationToken = default);
    Task<AppearanceSetResponse?> GetSetAsync(Guid ownerUserId, Guid setId, CancellationToken cancellationToken = default);
    Task<AppearanceSetResponse?> CreateSetAsync(Guid ownerUserId, CreateAppearanceSetRequest request, CancellationToken cancellationToken = default);
    Task<AppearanceResponse?> AddAppearanceAsync(Guid ownerUserId, Guid setId, CreateAppearanceRequest request, CancellationToken cancellationToken = default);
    Task<AppearanceSourceResponse?> AddSourceAsync(Guid ownerUserId, Guid appearanceId, CreateAppearanceSourceRequest request, CancellationToken cancellationToken = default);
    Task<AppearanceSetResponse?> SetOwnershipAsync(Guid ownerUserId, Guid appearanceId, AppearanceOwnershipRequest request, CancellationToken cancellationToken = default);
}
