using PortWatch.Domain.Models;

namespace PortWatch.Domain.Abstractions;

public interface ISystemClock
{
    DateTimeOffset UtcNow { get; }
}

public interface IPortSnapshotReader
{
    PortSnapshot Capture();
}

public interface IPortSnapshotStore
{
    Task<PortSnapshot?> GetLastAsync(CancellationToken cancellationToken);
    Task SaveAsync(PortSnapshot snapshot, CancellationToken cancellationToken);
}

public interface IPortEventRepository
{
    Task AppendAsync(PortWatchEvent watchEvent, CancellationToken cancellationToken);
    Task<IReadOnlyList<PortWatchEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken);
}

public interface IPortChangeDetector
{
    IReadOnlyList<PortChange> Diff(PortSnapshot? previous, PortSnapshot current);
}

public interface IPortAlertPolicy
{
    AlertSeverity Classify(PortChange change);
    bool ShouldNotify(PortChange change, AlertSeverity severity);
}

public interface IDetectorIotNotifier
{
    Task<bool> IsReachableAsync(CancellationToken cancellationToken);
    Task<bool> PublishAsync(PortWatchEvent watchEvent, CancellationToken cancellationToken);
}

public interface IFailedLogonReader
{
    IReadOnlyList<FailedLogonAttempt> ReadAfter(long lastRecordId, int maxEvents);
}

public interface IFirewallBanEnforcer
{
    void Ban(string ipAddress);
    void Unban(string ipAddress);
}

public interface IBanRepository
{
    Task<long> GetLogCursorAsync(CancellationToken cancellationToken);
    Task SaveLogCursorAsync(long recordId, CancellationToken cancellationToken);
    Task<int> CountRecentFailuresAsync(string ipAddress, DateTimeOffset sinceUtc, CancellationToken cancellationToken);
    Task AddFailureAsync(FailedLogonAttempt attempt, CancellationToken cancellationToken);
    Task UpsertBanAsync(FirewallBan ban, CancellationToken cancellationToken);
    Task<FirewallBan?> GetBanAsync(string ipAddress, CancellationToken cancellationToken);
    Task<IReadOnlyList<FirewallBan>> GetActiveBansAsync(DateTimeOffset utcNow, CancellationToken cancellationToken);
    Task<IReadOnlyList<FirewallBan>> GetExpiredBansAsync(DateTimeOffset utcNow, CancellationToken cancellationToken);
    Task RemoveBanAsync(string ipAddress, CancellationToken cancellationToken);
}

public interface IBanService
{
    Task<IReadOnlyList<FirewallBan>> GetActiveBansAsync(CancellationToken cancellationToken);
    Task ProcessFailedLogonsAsync(CancellationToken cancellationToken);
    Task ExpireBansAsync(CancellationToken cancellationToken);
    Task<bool> UnbanAsync(string ipAddress, CancellationToken cancellationToken);
    Task ApplyRescueFileAsync(CancellationToken cancellationToken);
    Task ReapplyActiveBansAsync(CancellationToken cancellationToken);
}

public interface IPortWatchCoordinator
{
    Task<PortWatchStatus> GetStatusAsync(CancellationToken cancellationToken);
    Task<PortWatchStatus> ScanAsync(CancellationToken cancellationToken);
}
