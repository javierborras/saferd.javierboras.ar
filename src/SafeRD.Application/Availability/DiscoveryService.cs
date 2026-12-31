using System.Diagnostics;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class DiscoveryService : IDiscoveryService
{
    private readonly ILanScanner _scanner;
    private readonly IDeviceRepository _deviceRepository;
    private readonly IStateRepository _stateRepository;
    private readonly IEventRepository _eventRepository;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ILogger<DiscoveryService> _logger;

    public DiscoveryService(
        ILanScanner scanner,
        IDeviceRepository deviceRepository,
        IStateRepository stateRepository,
        IEventRepository eventRepository,
        ISystemClock clock,
        IOptionsMonitor<MonitorOptions> options,
        ILogger<DiscoveryService> logger)
    {
        _scanner = scanner;
        _deviceRepository = deviceRepository;
        _stateRepository = stateRepository;
        _eventRepository = eventRepository;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async Task<ScanSummary> RunDiscoveryAsync(bool force, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var currentState = await _stateRepository.GetAsync(cancellationToken);

        if (!force && currentState.State is MonitorState.Outage or MonitorState.Suspect or MonitorState.Recovering)
        {
            var reason = $"Escaneo omitido porque el estado actual es {currentState.State} (se protege la cola de canarios).";
            _logger.LogInformation(reason);
            return new ScanSummary(now, true, reason, "-", 0, 0, 0, 0);
        }

        var sw = Stopwatch.StartNew();
        var (subnet, hosts) = await _scanner.ScanAsync(cancellationToken);
        var existingDevices = (await _deviceRepository.GetAllAsync(cancellationToken))
            .ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

        var opts = _options.CurrentValue;

        foreach (var host in hosts)
        {
            var id = !string.IsNullOrWhiteSpace(host.MacAddress) ? host.MacAddress! : host.IpAddress;

            if (existingDevices.TryGetValue(id, out var existing))
            {
                existing.IpAddress = host.IpAddress;
                if (!string.IsNullOrWhiteSpace(host.MacAddress))
                    existing.MacAddress = host.MacAddress;
                if (!string.IsNullOrWhiteSpace(host.Hostname))
                    existing.Hostname = host.Hostname;
                if (host.OpenTcpPort is > 0)
                    existing.PreferredTcpPort = host.OpenTcpPort;

                existing.LastSeenUtc = now;
                existing.LastProbeUp = true;
                existing.LastRttMs = host.RttMs;
                existing.ConsecutiveFailures = 0;
                existing.ReliabilityScore = Math.Min(100.0, Math.Round(existing.ReliabilityScore + 5.0, 2));

                await _deviceRepository.UpsertAsync(existing, cancellationToken);
            }
            else
            {
                var (status, exclusionReason) = EvaluateInitialExclusion(host, opts);
                var created = new CanaryDevice
                {
                    Id = id,
                    IpAddress = host.IpAddress,
                    MacAddress = host.MacAddress,
                    Hostname = host.Hostname,
                    PreferredTcpPort = host.OpenTcpPort,
                    Status = status,
                    ExclusionReason = exclusionReason,
                    ReliabilityScore = 60.0,
                    TotalProbes = 1,
                    SuccessfulProbes = 1,
                    ConsecutiveFailures = 0,
                    LastProbeUp = true,
                    LastRttMs = host.RttMs,
                    LastProbeDetail = host.RttMs.HasValue ? $"SCAN:{host.RttMs}ms" : "SCAN:OK",
                    FirstSeenUtc = now,
                    LastSeenUtc = now,
                    LastCheckedUtc = now
                };

                await _deviceRepository.UpsertAsync(created, cancellationToken);
            }
        }

        sw.Stop();

        var updatedAll = await _deviceRepository.GetAllAsync(cancellationToken);
        var activeCount = updatedAll.Count(d => d.Status == CanaryStatus.Active);
        var excludedCount = updatedAll.Count(d => d.Status == CanaryStatus.Excluded);

        var nextState = currentState with { LastScanUtc = now };
        await _stateRepository.SaveAsync(currentState, nextState, cancellationToken);

        var summaryMsg = $"Escaneo LAN ({subnet}) completado en {sw.ElapsedMilliseconds}ms: {hosts.Count} detectados, {activeCount} canarios activos, {excludedCount} excluidos.";
        await _eventRepository.AppendAsync("LAN_SCAN", "Info", summaryMsg, null, now, cancellationToken);
        _logger.LogInformation(summaryMsg);

        return new ScanSummary(
            now,
            false,
            force ? "Escaneo forzado por el usuario" : "Escaneo programado",
            subnet,
            hosts.Count,
            activeCount,
            excludedCount,
            sw.ElapsedMilliseconds);
    }

    private static (CanaryStatus Status, string? Reason) EvaluateInitialExclusion(DiscoveredHost host, MonitorOptions opts)
    {
        if (opts.ExcludedIps.Any(ip => ip.Equals(host.IpAddress, StringComparison.OrdinalIgnoreCase)))
        {
            return (CanaryStatus.Excluded, "IP excluida por configuración");
        }

        if (!string.IsNullOrWhiteSpace(host.MacAddress) &&
            opts.ExcludedMacs.Any(mac => mac.Equals(host.MacAddress, StringComparison.OrdinalIgnoreCase)))
        {
            return (CanaryStatus.Excluded, "MAC excluida por configuración");
        }

        if (!string.IsNullOrWhiteSpace(host.Hostname))
        {
            var matchedPattern = opts.AutoExcludeHostnamePatterns
                .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) &&
                                     host.Hostname.Contains(p, StringComparison.OrdinalIgnoreCase));
            if (matchedPattern is not null)
            {
                return (CanaryStatus.Excluded, $"Auto-excluido (posible batería/portátil: '{matchedPattern}')");
            }
        }

        return (CanaryStatus.Active, null);
    }
}
