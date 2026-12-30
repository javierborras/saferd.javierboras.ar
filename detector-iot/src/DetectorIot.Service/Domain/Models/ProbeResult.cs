namespace DetectorIot.Service.Domain.Models;

public sealed record ProbeResult(
    string TargetIp,
    bool IsUp,
    string Protocol,
    long? RttMs,
    string Detail);

public sealed record DiscoveredHost(
    string IpAddress,
    string? MacAddress,
    string? Hostname,
    int? OpenTcpPort,
    long? RttMs);

public sealed record MonitorEvent(
    long Id,
    DateTimeOffset TimestampUtc,
    string EventType,
    string Severity,
    string Message,
    string? Details = null);

public sealed record NotificationMessage(
    NotificationKind Kind,
    string Subject,
    string Body,
    DateTimeOffset CreatedUtc,
    string? TargetChannel = null,
    int AlertSequence = 1);
