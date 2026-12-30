using DetectorIot.CloudWatchdog.Configuration;
using DetectorIot.CloudWatchdog.Services;
using Microsoft.Extensions.Options;

namespace DetectorIot.CloudWatchdog.Services;

public sealed class WatchdogBackgroundService : BackgroundService
{
    private readonly WatchdogEvaluator _evaluator;
    private readonly IOptionsMonitor<WatchdogOptions> _options;
    private readonly ILogger<WatchdogBackgroundService> _logger;
    private DateTimeOffset _lastKeepAliveUtc = DateTimeOffset.MinValue;

    public WatchdogBackgroundService(
        WatchdogEvaluator evaluator,
        IOptionsMonitor<WatchdogOptions> options,
        ILogger<WatchdogBackgroundService> logger)
    {
        _evaluator = evaluator;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var opts = _options.CurrentValue;
            try
            {
                await _evaluator.EvaluateAsync(stoppingToken);

                var keepAliveInterval = TimeSpan.FromMinutes(Math.Max(2, opts.KeepAliveIntervalMinutes));
                if (!string.IsNullOrWhiteSpace(opts.PublicSelfUrl) && (DateTimeOffset.UtcNow - _lastKeepAliveUtc) >= keepAliveInterval)
                {
                    _lastKeepAliveUtc = DateTimeOffset.UtcNow;
                    var pingUrl = $"{opts.PublicSelfUrl.Trim().TrimEnd('/')}/api/iot/watchdog?keepalive=1";
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    await http.GetAsync(pingUrl, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error en ciclo de WatchdogBackgroundService.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(15, opts.EvaluationIntervalSeconds)), stoppingToken);
        }
    }
}
