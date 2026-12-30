namespace DetectorIot.Service.Domain.Models;

public sealed record PortWatchIngestRequest(
    DateTimeOffset TimestampUtc,
    string Kind,
    string Severity,
    int LocalPort,
    string Message,
    string? Details);

public sealed record PortWatchListenerDto(
    string Protocol,
    string LocalAddress,
    int LocalPort,
    int? ProcessId,
    string? ProcessName);

public sealed record PortWatchConnectionDto(
    string LocalAddress,
    int LocalPort,
    string RemoteAddress,
    int RemotePort,
    string State,
    int? ProcessId,
    string? ProcessName);

public sealed record PortWatchEventDto(
    long Id,
    DateTimeOffset TimestampUtc,
    string Kind,
    string Severity,
    int LocalPort,
    string Message,
    string? Details,
    bool Alerted);

public sealed record PortWatchBanDto(
    string IpAddress,
    string Reason,
    DateTimeOffset BannedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int FailureCount);

public sealed record PortWatchStatusDto(
    bool Available,
    string? Error,
    DateTimeOffset? LastScanUtc,
    bool BaselineReady,
    int ListenerCount,
    int ConnectionCount,
    int SensitiveListenerCount,
    IReadOnlyList<PortWatchListenerDto> Listeners,
    IReadOnlyList<PortWatchConnectionDto> WatchedConnections,
    IReadOnlyList<PortWatchEventDto> RecentEvents,
    IReadOnlyList<PortWatchBanDto> ActiveBans);
