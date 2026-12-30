using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Domain.Abstractions;

public interface ICanaryQueueSelector
{
    IReadOnlyList<CanaryDevice> BuildPriorityQueue(IEnumerable<CanaryDevice> allDevices);
    int ComputeEffectiveThreshold(int queueSize);
    void RecordProbeSuccess(CanaryDevice device, ProbeResult result, DateTimeOffset timestampUtc);
    void RecordProbeFailure(CanaryDevice device, ProbeResult result, DateTimeOffset timestampUtc);
}

public interface IOutageStateMachine
{
    StateTransitionResult EvaluateCascadeResult(
        MonitorState currentState,
        bool gatewayUp,
        int activeQueueCount,
        int thresholdK,
        int upCount,
        int downCount,
        bool fastConfirmFailed);
}

public sealed record StateTransitionResult(
    MonitorState NextState,
    bool StateChanged,
    bool ShouldTriggerOutageAlert,
    bool ShouldTriggerRecoveryAlert,
    string Reason);

public interface IDiscoveryService
{
    Task<ScanSummary> RunDiscoveryAsync(bool force, CancellationToken cancellationToken);
}

public interface ICascadeCheckService
{
    Task<CascadeCheckOutcome> RunCascadeCheckAsync(CancellationToken cancellationToken);
}

public interface IDailyHealthReportService
{
    Task<bool> SendDailyReportIfDueAsync(bool force, CancellationToken cancellationToken);
}

public interface IOutageMonitorCoordinator
{
    Task<HealthSnapshot> GetHealthSnapshotAsync(CancellationToken cancellationToken);
    Task<ScanSummary> TriggerScanAsync(bool force, CancellationToken cancellationToken);
    Task<CascadeCheckOutcome> TriggerCheckAsync(CancellationToken cancellationToken);
    Task<bool> SetDeviceStatusAsync(string deviceId, CanaryStatus status, string? reason, CancellationToken cancellationToken);
    Task<bool> AcknowledgeOutageAsync(string source, bool notifyCloud, CancellationToken cancellationToken);
    Task SendTestNotificationAsync(CancellationToken cancellationToken);
    Task SendTestPushAsync(CancellationToken cancellationToken);
    Task SendDailyReportNowAsync(CancellationToken cancellationToken);
}

public interface ICloudHeartbeatService
{
    bool? LastAttemptOk { get; }
    DateTimeOffset? LastSuccessUtc { get; }
    string? LastError { get; }
    void TriggerImmediateSync();
    Task WaitForNextTickOrSignalAsync(TimeSpan delay, CancellationToken cancellationToken);
    Task<bool> SendHeartbeatAsync(CancellationToken cancellationToken);
}
