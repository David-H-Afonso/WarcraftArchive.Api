using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;
using WarcraftArchive.Api.Domain.Sync;

namespace WarcraftArchive.Api.Infrastructure.ExternalServices;

public sealed class ProviderHttpClient : IProviderHttpClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ProviderHttpSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _providerGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _cooldowns = new(StringComparer.OrdinalIgnoreCase);

    public ProviderHttpClient(
        IHttpClientFactory httpClientFactory,
        IOptions<ProviderHttpSettings> settings,
        TimeProvider timeProvider)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _timeProvider = timeProvider;
    }

    public async Task<ProviderHttpResult> GetAsync(
        string provider,
        Uri uri,
        string? etag = null,
        DateTimeOffset? lastModified = null,
        CancellationToken cancellationToken = default)
    {
        provider = provider.Trim().ToLowerInvariant();
        if (uri.Scheme != Uri.UriSchemeHttps || !IsAllowedHost(provider, uri.Host))
            return ProviderHttpResult.Failure(SyncFailureKinds.ProviderUnavailable, "provider_host_not_allowed");

        var httpClient = _httpClientFactory.CreateClient("provider");
        var gate = _providerGates.GetOrAdd(provider, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var maxAttempts = Math.Clamp(_settings.MaxAttempts, 1, 5);
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                var cooldown = GetCooldown(provider);
                if (cooldown > TimeSpan.Zero)
                    await Task.Delay(cooldown, _timeProvider, cancellationToken);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_settings.TimeoutSeconds, 1, 300)));
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                if (!string.IsNullOrWhiteSpace(etag)) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
                if (lastModified.HasValue) request.Headers.IfModifiedSince = lastModified;

                try
                {
                    using var response = await httpClient.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        timeout.Token);
                    var retryAfter = ParseRetryAfter(response.Headers.RetryAfter);
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        return ProviderHttpResult.NotModified(
                            response.Headers.ETag?.Tag ?? etag,
                            response.Content.Headers.LastModified ?? lastModified);
                    }

                    if (response.IsSuccessStatusCode)
                    {
                        var body = await ReadLimitedAsync(response.Content, _settings.MaxResponseBytes, timeout.Token);
                        if (body == null)
                            return ProviderHttpResult.Failure(SyncFailureKinds.InvalidPayload, "provider_response_too_large");
                        return ProviderHttpResult.Success(
                            (int)response.StatusCode,
                            body,
                            response.Content.Headers.ContentType?.MediaType,
                            response.Headers.ETag?.Tag,
                            response.Content.Headers.LastModified);
                    }

                    var failure = ClassifyStatus(response.StatusCode, retryAfter);
                    if (!ShouldRetry(failure.FailureKind) || attempt == maxAttempts)
                        return failure;
                    if (retryAfter.HasValue && retryAfter.Value > TimeSpan.FromSeconds(Math.Max(0, _settings.MaxInlineRetryDelaySeconds)))
                    {
                        SetCooldown(provider, retryAfter.Value);
                        return failure;
                    }
                    if (failure.FailureKind == SyncFailureKinds.RateLimited && retryAfter.HasValue)
                        SetCooldown(provider, retryAfter.Value);
                    await Task.Delay(GetRetryDelay(attempt, retryAfter), _timeProvider, cancellationToken);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    var failure = ProviderHttpResult.Failure(SyncFailureKinds.Timeout, "provider_timeout");
                    if (attempt == maxAttempts) return failure;
                    await Task.Delay(GetRetryDelay(attempt, null), _timeProvider, cancellationToken);
                }
                catch (HttpRequestException)
                {
                    var failure = ProviderHttpResult.Failure(SyncFailureKinds.ProviderUnavailable, "provider_unavailable");
                    if (attempt == maxAttempts) return failure;
                    await Task.Delay(GetRetryDelay(attempt, null), _timeProvider, cancellationToken);
                }
            }
        }
        finally
        {
            gate.Release();
        }

        return ProviderHttpResult.Failure(SyncFailureKinds.ProviderUnavailable, "provider_unavailable");
    }

    private bool IsAllowedHost(string provider, string host)
    {
        if (!_settings.AllowedHosts.TryGetValue(provider, out var allowedHosts)) return false;
        return allowedHosts.Any(allowed =>
            string.Equals(allowed, host, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith($".{allowed}", StringComparison.OrdinalIgnoreCase));
    }

    private TimeSpan GetCooldown(string provider)
    {
        if (!_cooldowns.TryGetValue(provider, out var until)) return TimeSpan.Zero;
        var remaining = until - _timeProvider.GetUtcNow();
        if (remaining <= TimeSpan.Zero) _cooldowns.TryRemove(provider, out _);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private void SetCooldown(string provider, TimeSpan delay)
    {
        if (delay > TimeSpan.Zero)
            _cooldowns[provider] = _timeProvider.GetUtcNow().Add(delay);
    }

    private TimeSpan GetRetryDelay(int attempt, TimeSpan? retryAfter)
    {
        var baseDelay = Math.Max(0, _settings.BaseRetryDelayMilliseconds);
        var exponential = baseDelay * (1 << Math.Min(attempt - 1, 4));
        var jitter = baseDelay == 0 ? 0 : Random.Shared.Next(0, Math.Max(1, baseDelay / 2));
        var calculated = TimeSpan.FromMilliseconds(exponential + jitter);
        return retryAfter > calculated ? retryAfter.Value : calculated;
    }

    private static bool ShouldRetry(string? failureKind) => failureKind is
        SyncFailureKinds.RateLimited
        or SyncFailureKinds.Timeout
        or SyncFailureKinds.ServerError
        or SyncFailureKinds.ProviderUnavailable;

    private static ProviderHttpResult ClassifyStatus(HttpStatusCode status, TimeSpan? retryAfter) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            ProviderHttpResult.Failure(SyncFailureKinds.Unauthorized, "provider_unauthorized", (int)status),
        HttpStatusCode.NotFound =>
            ProviderHttpResult.Failure(SyncFailureKinds.NotFound, "provider_not_found", (int)status),
        (HttpStatusCode)429 =>
            ProviderHttpResult.Failure(SyncFailureKinds.RateLimited, "provider_rate_limited", (int)status, retryAfter),
        _ when (int)status >= 500 =>
            ProviderHttpResult.Failure(SyncFailureKinds.ServerError, "provider_server_error", (int)status, retryAfter),
        _ => ProviderHttpResult.Failure(SyncFailureKinds.ProviderUnavailable, "provider_http_error", (int)status),
    };

    private TimeSpan? ParseRetryAfter(System.Net.Http.Headers.RetryConditionHeaderValue? value)
    {
        if (value == null) return null;
        if (value.Delta.HasValue) return value.Delta.Value;
        if (value.Date.HasValue)
        {
            var delay = value.Date.Value - _timeProvider.GetUtcNow();
            return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
        }
        return null;
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        maxBytes = Math.Max(1, maxBytes);
        var declaredLength = content.Headers.ContentLength;
        if (declaredLength.HasValue && declaredLength.Value > maxBytes) return null;
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        await using var memory = new MemoryStream();
        var buffer = new byte[81920];
        var total = 0L;
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            total += read;
            if (total > maxBytes) return null;
            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        return memory.ToArray();
    }
}
