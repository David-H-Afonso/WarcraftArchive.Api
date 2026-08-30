using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IGoalService
{
    Task<IReadOnlyList<GoalResponse>> GetAllAsync(Guid ownerUserId, bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<GoalResponse?> GetAsync(Guid ownerUserId, Guid goalId, CancellationToken cancellationToken = default);
    Task<GoalResponse?> CreateAsync(Guid ownerUserId, CreateGoalRequest request, CancellationToken cancellationToken = default);
    Task<bool> ArchiveAsync(Guid ownerUserId, Guid goalId, CancellationToken cancellationToken = default);
    Task<TodayResponse> GetTodayAsync(Guid ownerUserId, CancellationToken cancellationToken = default);
    Task<GoalActionResponse?> ApplyActionAsync(Guid ownerUserId, Guid activityId, GoalActionRequest request, CancellationToken cancellationToken = default);
    Task<bool> UndoActionAsync(Guid ownerUserId, Guid completionId, CancellationToken cancellationToken = default);
}
