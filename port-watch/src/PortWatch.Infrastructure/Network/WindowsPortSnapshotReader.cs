using System.Diagnostics;
using System.Net.NetworkInformation;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;
using Microsoft.Extensions.Options;

namespace PortWatch.Infrastructure.Network;

public sealed class WindowsPortSnapshotReader : IPortSnapshotReader
{
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<PortWatchOptions> _options;

    public WindowsPortSnapshotReader(ISystemClock clock, IOptionsMonitor<PortWatchOptions> options)
    {
        _clock = clock;
        _options = options;
    }

    public PortSnapshot Capture()
    {
        var properties = IPGlobalProperties.GetIPGlobalProperties();
        var processNames = SafeProcessNames();
        var watchedPorts = _options.CurrentValue.WatchedConnectionPorts.ToHashSet();

        var listeners = new List<PortListener>();
        foreach (var endpoint in properties.GetActiveTcpListeners())
        {
            listeners.Add(new PortListener(
                PortProtocol.Tcp,
                endpoint.Address.ToString(),
                endpoint.Port,
                null,
                null));
        }

        foreach (var endpoint in properties.GetActiveUdpListeners())
        {
            listeners.Add(new PortListener(
                PortProtocol.Udp,
                endpoint.Address.ToString(),
                endpoint.Port,
                null,
                null));
        }

        var connections = new List<PortConnection>();
        foreach (var connection in properties.GetActiveTcpConnections())
        {
            if (connection.State != TcpState.Established)
            {
                continue;
            }

            if (!watchedPorts.Contains(connection.LocalEndPoint.Port))
            {
                continue;
            }

            connections.Add(new PortConnection(
                connection.LocalEndPoint.Address.ToString(),
                connection.LocalEndPoint.Port,
                connection.RemoteEndPoint.Address.ToString(),
                connection.RemoteEndPoint.Port,
                connection.State.ToString(),
                null,
                null));
        }

        TcpProcessTable.TryEnrich(listeners, connections, processNames);

        return new PortSnapshot(
            _clock.UtcNow,
            listeners
                .OrderBy(l => l.LocalPort)
                .ThenBy(l => l.Protocol)
                .ThenBy(l => l.LocalAddress, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            connections
                .OrderBy(c => c.LocalPort)
                .ThenBy(c => c.RemoteAddress, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    private static Dictionary<int, string> SafeProcessNames()
    {
        var map = new Dictionary<int, string>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                map[process.Id] = process.ProcessName;
            }
            catch
            {
                // El proceso pudo terminar entre el listado y la lectura del nombre.
            }
            finally
            {
                process.Dispose();
            }
        }

        return map;
    }
}
