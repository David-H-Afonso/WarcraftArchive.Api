using Microsoft.Extensions.Options;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Configuration;

namespace WarcraftArchive.Api.Infrastructure.Sync;

public sealed class SyncBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SyncSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SyncBackgroundService> _logger;

    public SyncBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<SyncSettings> settings,
        TimeProvider timeProvider,
        ILogger<SyncBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastMaintenance = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var sync = scope.ServiceProvider.GetRequiredService<ISyncService>();
                await sync.ProcessNextQueuedAsync(stoppingToken);
                await scope.ServiceProvider.GetRequiredService<IMediaService>()
                    .ProcessPendingAsync(Math.Clamp(_settings.MaxDueCursorsPerPass, 1, 100), stoppingToken);

                if (_timeProvider.GetUtcNow() - lastMaintenance >=
                    TimeSpan.FromMinutes(Math.Max(1, _settings.MaintenanceIntervalMinutes)))
                {
                    await scope.ServiceProvider.GetRequiredService<ISyncMaintenanceService>()
                        .RunOnceAsync(stoppingToken);
                    lastMaintenance = _timeProvider.GetUtcNow();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Sync worker iteration failed");
            }

            try
            {
                await Task.Delay(Math.Max(100, _settings.WorkerPollMilliseconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
