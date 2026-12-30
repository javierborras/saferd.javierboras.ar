using Microsoft.Extensions.Options;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;

namespace PortWatch.Service;

public sealed class PortScanWorker : BackgroundService
{
    private readonly IPortWatchCoordinator _coordinator;
    private readonly IOptionsMonitor<PortWatchOptions> _options;
    private readonly ILogger<PortScanWorker> _logger;

    public PortScanWorker(
        IPortWatchCoordinator coordinator,
        IOptionsMonitor<PortWatchOptions> options,
        ILogger<PortScanWorker> logger)
    {
        _coordinator = coordinator;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _coordinator.ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Falló el escaneo de puertos.");
            }

            var delay = TimeSpan.FromSeconds(Math.Max(5, _options.CurrentValue.ScanIntervalSeconds));
            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
