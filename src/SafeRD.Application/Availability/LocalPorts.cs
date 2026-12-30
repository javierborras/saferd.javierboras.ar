using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace DetectorIot.Service.Application;

public interface IPortEventSink
{
    Task IngestAsync(PortWatchIngestRequest request, CancellationToken cancellationToken);
}

public sealed class LocalNotifier(IPortEventSink sink) : IDetectorIotNotifier
{
    public Task<bool> IsReachableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public async Task<bool> PublishAsync(PortWatchEvent item, CancellationToken cancellationToken)
    {
        await sink.IngestAsync(new(item.TimestampUtc, item.Kind.ToString(), item.Severity.ToString(),
            item.LocalPort, item.Message, item.Details), cancellationToken);
        return true;
    }
}

public sealed class LocalPortStatus(IPortWatchCoordinator coordinator,
    IOptionsMonitor<Configuration.PortWatchOptions> options) : IPortWatchClient
{
    public async Task<PortWatchStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!options.CurrentValue.Enabled)
            return new(false, "Integración deshabilitada", null, false, 0, 0, 0, [], [], [], []);
        var s = await coordinator.GetStatusAsync(cancellationToken);
        return new(true, null, s.LastScanUtc, s.BaselineReady, s.ListenerCount, s.ConnectionCount,
            s.SensitiveListenerCount,
            s.Listeners.Select(x => new PortWatchListenerDto(x.Protocol.ToString(), x.LocalAddress, x.LocalPort, x.ProcessId, x.ProcessName)).ToList(),
            s.WatchedConnections.Select(x => new PortWatchConnectionDto(x.LocalAddress, x.LocalPort, x.RemoteAddress, x.RemotePort, x.State, x.ProcessId, x.ProcessName)).ToList(),
            s.RecentEvents.Select(x => new PortWatchEventDto(x.Id, x.TimestampUtc, x.Kind.ToString(), x.Severity.ToString(), x.LocalPort, x.Message, x.Details, x.Alerted)).ToList(),
            s.ActiveBans.Select(x => new PortWatchBanDto(x.IpAddress, x.Reason, x.BannedAtUtc, x.ExpiresAtUtc, x.FailureCount)).ToList());
    }
}
