using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Enums;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface ITrackingService
{
    Task<List<TrackingDto>> GetAllAsync(
        Guid ownerUserId, Guid? characterId, TrackingStatus? status, Frequency? frequency,
        string? expansion, Guid? motiveId, Guid? contentId);

    Task<TrackingDto?> GetByIdAsync(Guid id, Guid ownerUserId);
    Task<TodayResponse> GetTodayAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<(TrackingActionResponse? Response, string? Error)> ApplyActionAsync(
        Guid id,
        Guid ownerUserId,
        TrackingActionRequest request,
        CancellationToken cancellationToken = default);
    Task<(TrackingDto? Dto, string? Error)> CreateAsync(Guid ownerUserId, CreateTrackingRequest request);
    Task<(TrackingDto? Dto, string? Error)> UpdateAsync(Guid id, Guid ownerUserId, UpdateTrackingRequest request);
    Task<bool> DeleteAsync(Guid id, Guid ownerUserId);
    Task<(HouseholdTrackingStatusDetail? Detail, string? Error)> UpdateHouseholdStatusAsync(
        Guid id,
        Guid ownerUserId,
        UpdateHouseholdTrackingStatusRequest request,
        CancellationToken cancellationToken = default);
}
