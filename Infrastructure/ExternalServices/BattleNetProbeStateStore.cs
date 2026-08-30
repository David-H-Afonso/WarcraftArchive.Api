using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using WarcraftArchive.Api.Contracts;

namespace WarcraftArchive.Api.Infrastructure.ExternalServices;

public sealed class BattleNetProbeStateStore(TimeProvider timeProvider)
{
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _states = new(StringComparer.Ordinal);
    private BattleNetProbeSummary? _lastSummary;

    public string Create()
    {
        var now = timeProvider.GetUtcNow();
        foreach (var state in _states.Where(entry => entry.Value <= now))
            _states.TryRemove(state.Key, out _);

        var value = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        _states[value] = now.Add(StateLifetime);
        return value;
    }

    public bool Consume(string state)
    {
        if (string.IsNullOrWhiteSpace(state) || !_states.TryRemove(state, out var expiresAt))
            return false;

        return expiresAt > timeProvider.GetUtcNow();
    }

    public BattleNetProbeSummary? GetLastSummary() => Volatile.Read(ref _lastSummary);

    public void SetLastSummary(BattleNetProbeSummary summary) => Volatile.Write(ref _lastSummary, summary);
}
