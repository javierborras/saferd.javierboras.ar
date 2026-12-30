using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class PortWatchCoordinator : IPortWatchCoordinator
{
    private readonly IPortSnapshotReader _reader;
    private readonly IPortSnapshotStore _snapshotStore;
    private readonly IPortEventRepository _events;
    private readonly IPortChangeDetector _detector;
    private readonly IPortAlertPolicy _alertPolicy;
    private readonly IDetectorIotNotifier _detectorIot;
    private readonly IBanService _bans;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<PortWatchOptions> _options;
    private readonly ILogger<PortWatchCoordinator> _logger;
    private readonly SemaphoreSlim _scanLock = new(1, 1);

    public PortWatchCoordinator(
        IPortSnapshotReader reader,
        IPortSnapshotStore snapshotStore,
        IPortEventRepository events,
        IPortChangeDetector detector,
        IPortAlertPolicy alertPolicy,
        IDetectorIotNotifier detectorIot,
        IBanService bans,
        ISystemClock clock,
        IOptionsMonitor<PortWatchOptions> options,
        ILogger<PortWatchCoordinator> logger)
    {
        _reader = reader;
        _snapshotStore = snapshotStore;
        _events = events;
        _detector = detector;
        _alertPolicy = alertPolicy;
        _detectorIot = detectorIot;
        _bans = bans;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async Task<PortWatchStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var snapshot = await _snapshotStore.GetLastAsync(cancellationToken);
        return await BuildStatusAsync(snapshot, cancellationToken);
    }

    public async Task<PortWatchStatus> ScanAsync(CancellationToken cancellationToken)
    {
        await _scanLock.WaitAsync(cancellationToken);
        try
        {
            var previous = await _snapshotStore.GetLastAsync(cancellationToken);
            var current = _reader.Capture();
            var changes = _detector.Diff(previous, current);

            foreach (var change in changes)
            {
                await PersistAndNotifyAsync(change, cancellationToken);
            }

            await _snapshotStore.SaveAsync(current, cancellationToken);

            if (previous is null)
            {
                _logger.LogInformation(
                    "Baseline de puertos capturado: {Listeners} listeners, {Connections} conexiones vigiladas.",
                    current.Listeners.Count,
                    current.Connections.Count);
            }

            return await BuildStatusAsync(current, cancellationToken);
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private async Task PersistAndNotifyAsync(PortChange change, CancellationToken cancellationToken)
    {
        var severity = _alertPolicy.Classify(change);
        var shouldNotify = _alertPolicy.ShouldNotify(change, severity);
        var watchEvent = new PortWatchEvent(
            0,
            _clock.UtcNow,
            change.Kind,
            severity,
            change.LocalPort,
            change.Summary,
            BuildDetails(change),
            false);

        await _events.AppendAsync(watchEvent, cancellationToken);

        if (!shouldNotify || !_options.CurrentValue.NotifyDetectorIot)
        {
            return;
        }

        var published = await _detectorIot.PublishAsync(watchEvent with { Alerted = true }, cancellationToken);
        if (!published)
        {
            _logger.LogWarning("Detector IoT no recibió el evento de puerto {Port}: {Message}", change.LocalPort, change.Summary);
        }
    }

    private async Task<PortWatchStatus> BuildStatusAsync(PortSnapshot? snapshot, CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        var recent = await _events.GetRecentAsync(40, cancellationToken);
        var reachable = await _detectorIot.IsReachableAsync(cancellationToken);
        var activeBans = await _bans.GetActiveBansAsync(cancellationToken);
        var listeners = snapshot?.Listeners ?? [];
        var connections = snapshot?.Connections ?? [];
        var lastScan = snapshot?.CapturedUtc;
        DateTimeOffset? nextScan = lastScan?.AddSeconds(Math.Max(5, opts.ScanIntervalSeconds));

        return new PortWatchStatus(
            lastScan,
            nextScan,
            snapshot is not null,
            listeners.Count,
            connections.Count,
            listeners.Count(l => opts.SensitivePorts.Contains(l.LocalPort) || opts.ExpectedPorts.Contains(l.LocalPort)),
            reachable,
            listeners,
            connections,
            recent,
            activeBans);
    }

    private static string BuildDetails(PortChange change)
    {
        var process = string.IsNullOrWhiteSpace(change.ProcessName)
            ? (change.ProcessId?.ToString() ?? "proceso desconocido")
            : $"{change.ProcessName} ({change.ProcessId})";

        return change.RemoteAddress is null
            ? $"{change.Protocol} {change.LocalAddress}:{change.LocalPort} · {process}"
            : $"{change.RemoteAddress}:{change.RemotePort} → {change.LocalAddress}:{change.LocalPort} · {process}";
    }
}
