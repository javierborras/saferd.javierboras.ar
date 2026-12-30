using PortWatch.Domain.Abstractions;

namespace PortWatch.Service;

public sealed class BanMaintenanceWorker : BackgroundService
{
    private readonly IBanService _bans;
    private readonly ILogger<BanMaintenanceWorker> _logger;

    public BanMaintenanceWorker(IBanService bans, ILogger<BanMaintenanceWorker> logger)
    {
        _bans = bans;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Directory.CreateDirectory(@"C:\ProgramData\PortWatch");

        try
        {
            await _bans.ReapplyActiveBansAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron reaplicar los bans activos al firewall.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _bans.ApplyRescueFileAsync(stoppingToken);
                await _bans.ProcessFailedLogonsAsync(stoppingToken);
                await _bans.ExpireBansAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Falló el ciclo de bans.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
