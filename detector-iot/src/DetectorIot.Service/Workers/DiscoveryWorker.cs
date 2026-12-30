using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Workers;

/// <summary>
/// Periodically scans the LAN every ScanIntervalHours (default 2 hours) to refresh the canary pool.
/// Also runs an initial scan on startup if no scan has happened recently.
/// </summary>
public sealed class DiscoveryWorker : BackgroundService
{
    private readonly IOutageMonitorCoordinator _coordinator;
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ILogger<DiscoveryWorker> _logger;

    public DiscoveryWorker(
        IOutageMonitorCoordinator coordinator,
        IOptionsMonitor<MonitorOptions> options,
        ILogger<DiscoveryWorker> logger)
    {
        _coordinator = coordinator;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Give host a moment to finish starting Kestrel
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _coordinator.TriggerScanAsync(force: false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en el escaneo periódico de canarios.");
            }

            var intervalHours = Math.Max(1, _options.CurrentValue.ScanIntervalHours);
            await Task.Delay(TimeSpan.FromHours(intervalHours), stoppingToken);
        }
    }
}
