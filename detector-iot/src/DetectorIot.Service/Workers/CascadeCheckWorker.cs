using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Workers;

/// <summary>
/// Runs the cascade canary check every CheckIntervalMinutes (default 10 min) while Online,
/// or every OutageCheckIntervalSeconds (default 60s) while in Outage/Recovering.
/// </summary>
public sealed class CascadeCheckWorker : BackgroundService
{
    private readonly IOutageMonitorCoordinator _coordinator;
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ILogger<CascadeCheckWorker> _logger;

    public CascadeCheckWorker(
        IOutageMonitorCoordinator coordinator,
        IOptionsMonitor<MonitorOptions> options,
        ILogger<CascadeCheckWorker> logger)
    {
        _coordinator = coordinator;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait briefly so initial DiscoveryWorker scan can populate the queue
        await Task.Delay(TimeSpan.FromSeconds(12), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var nextDelay = TimeSpan.FromMinutes(Math.Max(1, _options.CurrentValue.CheckIntervalMinutes));
            try
            {
                var outcome = await _coordinator.TriggerCheckAsync(stoppingToken);
                if (outcome.CurrentState is MonitorState.Outage or MonitorState.Recovering)
                {
                    nextDelay = TimeSpan.FromSeconds(Math.Max(15, _options.CurrentValue.OutageCheckIntervalSeconds));
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error durante el chequeo en cascada de canarios.");
            }

            await Task.Delay(nextDelay, stoppingToken);
        }
    }
}
