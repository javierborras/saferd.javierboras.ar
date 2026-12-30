namespace PortWatch.Domain.Models;

public enum PortProtocol
{
    Tcp = 0,
    Udp = 1
}

public enum PortChangeKind
{
    ListenerOpened = 0,
    ListenerClosed = 1,
    ConnectionOpened = 2,
    ConnectionClosed = 3
}

public enum AlertSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

public sealed record PortListener(
    PortProtocol Protocol,
    string LocalAddress,
    int LocalPort,
    int? ProcessId,
    string? ProcessName);

public sealed record PortConnection(
    string LocalAddress,
    int LocalPort,
    string RemoteAddress,
    int RemotePort,
    string State,
    int? ProcessId,
    string? ProcessName);

public sealed record PortSnapshot(
    DateTimeOffset CapturedUtc,
    IReadOnlyList<PortListener> Listeners,
    IReadOnlyList<PortConnection> Connections);

public sealed record PortChange(
    PortChangeKind Kind,
    PortProtocol Protocol,
    int LocalPort,
    string LocalAddress,
    string? RemoteAddress,
    int? RemotePort,
    int? ProcessId,
    string? ProcessName,
    string Summary);

public sealed record PortWatchEvent(
    long Id,
    DateTimeOffset TimestampUtc,
    PortChangeKind Kind,
    AlertSeverity Severity,
    int LocalPort,
    string Message,
    string? Details,
    bool Alerted);

public sealed record PortWatchStatus(
    DateTimeOffset? LastScanUtc,
    DateTimeOffset? NextScanUtc,
    bool BaselineReady,
    int ListenerCount,
    int ConnectionCount,
    int SensitiveListenerCount,
    bool DetectorIotReachable,
    IReadOnlyList<PortListener> Listeners,
    IReadOnlyList<PortConnection> WatchedConnections,
    IReadOnlyList<PortWatchEvent> RecentEvents,
    IReadOnlyList<FirewallBan> ActiveBans);
