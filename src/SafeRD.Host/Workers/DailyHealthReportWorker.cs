using DetectorIot.Service.Domain.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DetectorIot.Service.Workers;

/// <summary>
/// Checks every minute whether the daily health summary email is due and dispatches it once per day.
/// </summary>
public sealed class DailyHealthReportWorker : BackgroundService
{
    private readonly IDailyHealthReportService _dailyReportService;
    private readonly ILogger<DailyHealthReportWorker> _logger;

    public DailyHealthReportWorker(
        IDailyHealthReportService dailyReportService,
        ILogger<DailyHealthReportWorker> logger)
    {
        _dailyReportService = dailyReportService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _dailyReportService.SendDailyReportIfDueAsync(force: false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error evaluando/enviando el reporte diario de salud.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
