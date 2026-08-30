using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IReputationService
{
    Task<IReadOnlyList<ReputationTrackResponse>> GetAllAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<FactionResponse?> CreateFactionAsync(Guid ownerUserId, CreateFactionRequest request, CancellationToken cancellationToken = default);
    Task<ReputationTrackResponse?> CreateTrackAsync(Guid ownerUserId, CreateReputationTrackRequest request, CancellationToken cancellationToken = default);
    Task<ReputationTrackResponse?> UpdateProgressAsync(Guid ownerUserId, Guid trackId, ReputationProgressRequest request, CancellationToken cancellationToken = default);
    Task<ReputationSourceResponse?> AddSourceAsync(Guid ownerUserId, Guid trackId, CreateReputationSourceRequest request, CancellationToken cancellationToken = default);
    Task<ReputationRewardResponse?> AddRewardAsync(Guid ownerUserId, Guid trackId, CreateReputationRewardRequest request, CancellationToken cancellationToken = default);
}
