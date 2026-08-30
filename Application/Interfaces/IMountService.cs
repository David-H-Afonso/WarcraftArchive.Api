using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IMountService
{
    Task<IReadOnlyList<MountResponse>> GetAllAsync(Guid ownerUserId, bool missingOnly = false, CancellationToken cancellationToken = default);
    Task<MountResponse?> GetAsync(Guid ownerUserId, Guid mountId, CancellationToken cancellationToken = default);
    Task<MountResponse?> CreateAsync(Guid ownerUserId, CreateMountRequest request, CancellationToken cancellationToken = default);
    Task<MountResponse?> FollowCatalogMountAsync(Guid ownerUserId, FollowCatalogMountRequest request, CancellationToken cancellationToken = default);
    Task<MountResponse?> RefreshFromCatalogAsync(Guid ownerUserId, Guid mountId, CancellationToken cancellationToken = default);
    Task<MountSourceResponse?> AddSourceAsync(Guid ownerUserId, Guid mountId, CreateMountSourceRequest request, CancellationToken cancellationToken = default);
    Task<MountResponse?> SetOwnershipAsync(Guid ownerUserId, Guid mountId, MountOwnershipRequest request, CancellationToken cancellationToken = default);
    Task<MountAttemptResponse?> AddAttemptAsync(Guid ownerUserId, Guid sourceId, MountAttemptRequest request, CancellationToken cancellationToken = default);
    Task<int> ApplyCollectionAsync(Guid ownerUserId, IReadOnlySet<string> externalIds, CancellationToken cancellationToken = default);
}
