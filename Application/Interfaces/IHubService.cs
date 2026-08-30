using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IHubService
{
    Task<IReadOnlyList<CharacterHubResponse>> GetAllAsync(Guid ownerUserId, string? hubType = null, CancellationToken cancellationToken = default);
    Task<CharacterHubResponse?> CreateAsync(Guid ownerUserId, CreateHubRequest request, CancellationToken cancellationToken = default);
    Task<CharacterHubResponse?> UpdateAsync(Guid ownerUserId, Guid hubId, UpdateHubRequest request, CancellationToken cancellationToken = default);
    Task<HubBuildingResponse?> AddBuildingAsync(Guid ownerUserId, Guid hubId, CreateBuildingRequest request, CancellationToken cancellationToken = default);
    Task<HubMissionResponse?> AddMissionAsync(Guid ownerUserId, Guid hubId, CreateHubMissionRequest request, CancellationToken cancellationToken = default);
    Task<HubWorkOrderResponse?> AddWorkOrderAsync(Guid ownerUserId, Guid hubId, CreateWorkOrderRequest request, CancellationToken cancellationToken = default);
    Task<HubChampionResponse?> AddChampionAsync(Guid ownerUserId, Guid hubId, CreateChampionRequest request, CancellationToken cancellationToken = default);
    Task<HubAdvancementResponse?> AddAdvancementAsync(Guid ownerUserId, Guid hubId, CreateAdvancementRequest request, CancellationToken cancellationToken = default);
}
