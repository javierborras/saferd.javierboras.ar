using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Workers;

/// <summary>
/// Sends periodic bidirectional heartbeats to the external Cloud Watchdog (MonsterASP).
/// Supports immediate wake-up signals when outage state or local ACK changes.
/// </summary>
public sealed class CloudHeartbeatWorker : BackgroundService
{
    private readonly ICloudHeartbeatService _heartbeatService;
    private readonly IStateRepository _stateRepository;
    private readonly IOptionsMonitor<CloudHeartbeatOptions> _options;
    private readonly ILogger<CloudHeartbeatWorker> _logger;

    public CloudHeartbeatWorker(
        ICloudHeartbeatService heartbeatService,
        IStateRepository stateRepository,
        IOptionsMonitor<CloudHeartbeatOptions> options,
        ILogger<CloudHeartbeatWorker> logger)
    {
        _heartbeatService = heartbeatService;
        _stateRepository = stateRepository;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var opts = _options.CurrentValue;
            TimeSpan nextDelay = TimeSpan.FromSeconds(Math.Max(15, opts.NormalIntervalSeconds));

            try
            {
                if (opts.Enabled && !string.IsNullOrWhiteSpace(opts.BaseUrl) && !string.IsNullOrWhiteSpace(opts.SharedSecret))
                {
                    await _heartbeatService.SendHeartbeatAsync(stoppingToken);
                    var state = await _stateRepository.GetAsync(stoppingToken);
                    if (state.State is MonitorState.Outage or MonitorState.Recovering)
                    {
                        nextDelay = TimeSpan.FromSeconds(Math.Max(10, opts.OutageIntervalSeconds));
                    }
                }
                else
                {
                    nextDelay = TimeSpan.FromSeconds(60);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en CloudHeartbeatWorker.");
            }

            try
            {
                await _heartbeatService.WaitForNextTickOrSignalAsync(nextDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
