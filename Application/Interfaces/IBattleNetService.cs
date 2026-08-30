using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IBattleNetService
{
    Task<BattleNetAuthorizationResponse?> CreateAuthorizationAsync(
        Guid userId,
        string? redirectUri = null,
        CancellationToken cancellationToken = default);

    Task<BattleNetCallbackResponse> CompleteAuthorizationAsync(
        string code,
        string state,
        CancellationToken cancellationToken = default);

    Task<BattleNetConnectionResponse?> GetConnectionAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<BattleNetOperationResponse> SyncRosterAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<BattleNetConnectionResponse?> SetSelectedRealmsAsync(
        Guid userId,
        IReadOnlyList<string>? realms,
        CancellationToken cancellationToken = default);

    Task<bool> DisconnectAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
