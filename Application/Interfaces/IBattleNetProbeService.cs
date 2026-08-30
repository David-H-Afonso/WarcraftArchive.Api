using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Application.Interfaces;

public interface IBattleNetProbeService
{
    string CreateAuthorizationUrl();

    BattleNetProbeSummary? GetLastSummary();

    Task<BattleNetProbeCompletion> CompleteAsync(
        string code,
        string state,
        CancellationToken cancellationToken = default);
}
