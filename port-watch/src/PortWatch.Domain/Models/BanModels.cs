namespace PortWatch.Domain.Models;

public sealed record FailedLogonAttempt(
    long RecordId,
    DateTimeOffset TimestampUtc,
    string IpAddress,
    string? TargetUser,
    string? LogonType);

public sealed record FirewallBan(
    string IpAddress,
    string Reason,
    DateTimeOffset BannedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int FailureCount);
