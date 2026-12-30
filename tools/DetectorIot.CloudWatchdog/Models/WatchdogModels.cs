namespace DetectorIot.CloudWatchdog.Models;

public sealed record VapidSyncDto(string PublicKey, string PrivateKey, string Subject);

public sealed record PushSubscriptionDto(string Endpoint, string P256dh, string Auth, string? DeviceLabel);

public sealed record WolTargetDto(string MacAddress, string BroadcastAddress, int Port = 9);

public sealed record WakeRequestDto(string? Source, string? MacAddress, string? BroadcastAddress, int? Port);

public sealed record WolRelayPollRequest(string? RelayName, string? LocalIp);

public sealed record WolRelayResultRequest(string RequestId, bool Succeeded, string? RelayName, string? Detail);

public sealed record PendingWakeCommand(
    string RequestId,
    DateTimeOffset RequestedUtc,
    DateTimeOffset ExpiresUtc,
    string RequestedBy,
    string MacAddress,
    string BroadcastAddress,
    int Port);

public sealed record WolResultRecord(
    string RequestId,
    DateTimeOffset CompletedUtc,
    bool Succeeded,
    string RelayName,
    string Detail);

public sealed record HeartbeatRequest(
    string? MachineName,
    DateTimeOffset? TimestampUtc,
    string? State,
    string? HealthLabel,
    bool GatewayUp,
    int ActiveCanaries,
    DateTimeOffset? OutageStartedUtc,
    bool IsOutageAcknowledged,
    DateTimeOffset? OutageAcknowledgedUtc,
    string? OutageAcknowledgedBy,
    DateTimeOffset? LastRecoveryUtc,
    DateTimeOffset? LastPushAlertUtc,
    DateTimeOffset? LastEmailAlertUtc,
    string? PublicBaseUrl,
    string? ApiToken,
    VapidSyncDto? Vapid,
    List<PushSubscriptionDto>? PushSubscriptions,
    WolTargetDto? WolTarget = null);

public sealed record HeartbeatResponse(
    bool Ok,
    bool AckRequested,
    DateTimeOffset? AckTimestampUtc,
    string? AckBy);

public sealed record AckRequest(string? Source);

public sealed record CloudEvent(
    DateTimeOffset TimestampUtc,
    string EventType,
    string Severity,
    string Message);

public sealed class WatchdogState
{
    public bool HasReceivedHeartbeat { get; set; }
    public DateTimeOffset? LastHeartbeatUtc { get; set; }
    public string? MachineName { get; set; }
    public string HomeState { get; set; } = "Unknown";
    public string HomeHealthLabel { get; set; } = "Esperando primer latido de casa...";
    public bool HomeGatewayUp { get; set; }
    public int HomeActiveCanaries { get; set; }
    public DateTimeOffset? HomeOutageStartedUtc { get; set; }
    public bool HomeOutageAcknowledged { get; set; }
    public DateTimeOffset? HomeOutageAcknowledgedUtc { get; set; }
    public string? HomeOutageAcknowledgedBy { get; set; }
    public DateTimeOffset? HomeLastRecoveryUtc { get; set; }
    public string? HomePublicBaseUrl { get; set; }

    public string? SyncedApiToken { get; set; }
    public VapidSyncDto? Vapid { get; set; }
    public List<PushSubscriptionDto> PushSubscriptions { get; set; } = [];

    public bool IsConnectionLost { get; set; }
    public DateTimeOffset? ConnectionLostStartedUtc { get; set; }
    public bool QuietInfoPushSentForCurrentLoss { get; set; }

    public DateTimeOffset? CloudAckUtc { get; set; }
    public string? CloudAckBy { get; set; }
    public bool PendingAckForHome { get; set; }

    public DateTimeOffset? LastCloudPushAlertUtc { get; set; }
    public DateTimeOffset? LastCloudEmailAlertUtc { get; set; }
    public int CloudPushAlertCount { get; set; }
    public int CloudEmailAlertCount { get; set; }

    public WolTargetDto? WolTarget { get; set; }
    public string? WolRelayName { get; set; }
    public string? WolRelayLocalIp { get; set; }
    public DateTimeOffset? WolRelayLastSeenUtc { get; set; }
    public PendingWakeCommand? PendingWake { get; set; }
    public WolResultRecord? LastWakeResult { get; set; }

    public List<CloudEvent> Events { get; set; } = [];

    public bool IsEffectiveAcknowledged => HomeOutageAcknowledged || CloudAckUtc.HasValue;

    public void AddEvent(string eventType, string severity, string message, DateTimeOffset timestampUtc)
    {
        Events.Insert(0, new CloudEvent(timestampUtc, eventType, severity, message));
        if (Events.Count > 100)
        {
            Events.RemoveRange(100, Events.Count - 100);
        }
    }
}
