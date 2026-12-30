namespace DetectorIot.Service.Domain.Models;

public sealed record ScanSummary(
    DateTimeOffset TimestampUtc,
    bool Skipped,
    string Reason,
    string SubnetScanned,
    int TotalDiscovered,
    int ActiveCanaries,
    int ExcludedDevices,
    long DurationMs);

public sealed record CascadeAttempt(
    int QueuePosition,
    string DeviceId,
    string IpAddress,
    string? Hostname,
    bool IsUp,
    string Detail,
    long? RttMs);

public sealed record CascadeCheckOutcome(
    DateTimeOffset TimestampUtc,
    MonitorState PreviousState,
    MonitorState CurrentState,
    bool GatewayUp,
    string? GatewayIp,
    int QueueSize,
    int ThresholdK,
    int ProbesExecuted,
    int UpCount,
    int DownCount,
    bool StateChanged,
    string Summary,
    IReadOnlyList<CascadeAttempt> Attempts);

public sealed record PersistedMonitorState(
    MonitorState State,
    DateTimeOffset? OutageStartedUtc,
    DateTimeOffset? LastScanUtc,
    DateTimeOffset? LastCheckUtc,
    DateTimeOffset? LastDailyReportUtc,
    string? LastCheckSummary,
    string? PreviousPowerSchemeGuid = null,
    DateTimeOffset? OutageAcknowledgedUtc = null,
    string? OutageAcknowledgedBy = null,
    DateTimeOffset? LastPushAlertUtc = null,
    DateTimeOffset? LastEmailAlertUtc = null,
    int PushAlertCount = 0,
    int EmailAlertCount = 0,
    DateTimeOffset? LastRecoveryUtc = null);

public sealed record HealthSnapshot(
    MonitorState State,
    string HealthLabel,
    bool IsHealthy,
    bool IsScanning,
    bool IsChecking,
    string? GatewayIp,
    bool? GatewayUp,
    string? ActivePowerScheme,
    int TotalDevices,
    int ActiveCanaries,
    int ExcludedDevices,
    int EffectiveThresholdK,
    DateTimeOffset? OutageStartedUtc,
    double? CurrentOutageSeconds,
    DateTimeOffset? LastScanUtc,
    DateTimeOffset? NextScanUtc,
    DateTimeOffset? LastCheckUtc,
    DateTimeOffset? NextCheckUtc,
    DateTimeOffset? LastDailyReportUtc,
    string? LastCheckSummary,
    IReadOnlyList<CanaryDevice> PriorityQueue,
    IReadOnlyList<CanaryDevice> ExcludedList,
    IReadOnlyList<MonitorEvent> RecentEvents,
    bool IsOutageAcknowledged = false,
    DateTimeOffset? OutageAcknowledgedUtc = null,
    string? OutageAcknowledgedBy = null,
    int PushAlertCount = 0,
    int EmailAlertCount = 0,
    bool? CloudHeartbeatOk = null,
    DateTimeOffset? LastCloudHeartbeatUtc = null);
