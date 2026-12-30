using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class PortSnapshotDiffer : IPortChangeDetector
{
    public IReadOnlyList<PortChange> Diff(PortSnapshot? previous, PortSnapshot current)
    {
        if (previous is null)
        {
            return [];
        }

        var changes = new List<PortChange>();
        DiffListeners(previous, current, changes);
        DiffConnections(previous, current, changes);
        return changes;
    }

    private static void DiffListeners(PortSnapshot previous, PortSnapshot current, List<PortChange> changes)
    {
        var previousKeys = previous.Listeners.ToDictionary(ListenerKey, StringComparer.OrdinalIgnoreCase);
        var currentKeys = current.Listeners.ToDictionary(ListenerKey, StringComparer.OrdinalIgnoreCase);

        foreach (var listener in current.Listeners)
        {
            if (previousKeys.ContainsKey(ListenerKey(listener)))
            {
                continue;
            }

            changes.Add(new PortChange(
                PortChangeKind.ListenerOpened,
                listener.Protocol,
                listener.LocalPort,
                listener.LocalAddress,
                null,
                null,
                listener.ProcessId,
                listener.ProcessName,
                $"Se abrió {listener.Protocol} {listener.LocalAddress}:{listener.LocalPort}"));
        }

        foreach (var listener in previous.Listeners)
        {
            if (currentKeys.ContainsKey(ListenerKey(listener)))
            {
                continue;
            }

            changes.Add(new PortChange(
                PortChangeKind.ListenerClosed,
                listener.Protocol,
                listener.LocalPort,
                listener.LocalAddress,
                null,
                null,
                listener.ProcessId,
                listener.ProcessName,
                $"Se cerró {listener.Protocol} {listener.LocalAddress}:{listener.LocalPort}"));
        }
    }

    private static void DiffConnections(PortSnapshot previous, PortSnapshot current, List<PortChange> changes)
    {
        var previousKeys = previous.Connections.ToDictionary(ConnectionKey, StringComparer.OrdinalIgnoreCase);
        var currentKeys = current.Connections.ToDictionary(ConnectionKey, StringComparer.OrdinalIgnoreCase);

        foreach (var connection in current.Connections)
        {
            if (previousKeys.ContainsKey(ConnectionKey(connection)))
            {
                continue;
            }

            changes.Add(new PortChange(
                PortChangeKind.ConnectionOpened,
                PortProtocol.Tcp,
                connection.LocalPort,
                connection.LocalAddress,
                connection.RemoteAddress,
                connection.RemotePort,
                connection.ProcessId,
                connection.ProcessName,
                $"Conexión nueva {connection.RemoteAddress}:{connection.RemotePort} → :{connection.LocalPort}"));
        }

        foreach (var connection in previous.Connections)
        {
            if (currentKeys.ContainsKey(ConnectionKey(connection)))
            {
                continue;
            }

            changes.Add(new PortChange(
                PortChangeKind.ConnectionClosed,
                PortProtocol.Tcp,
                connection.LocalPort,
                connection.LocalAddress,
                connection.RemoteAddress,
                connection.RemotePort,
                connection.ProcessId,
                connection.ProcessName,
                $"Conexión cerrada {connection.RemoteAddress}:{connection.RemotePort} → :{connection.LocalPort}"));
        }
    }

    private static string ListenerKey(PortListener listener) =>
        $"{listener.Protocol}|{NormalizeAddress(listener.LocalAddress)}|{listener.LocalPort}";

    private static string ConnectionKey(PortConnection connection) =>
        $"{NormalizeAddress(connection.LocalAddress)}|{connection.LocalPort}|{NormalizeAddress(connection.RemoteAddress)}|{connection.RemotePort}|{connection.State}";

    private static string NormalizeAddress(string address) =>
        address.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase)
            ? address["::ffff:".Length..]
            : address;
}
