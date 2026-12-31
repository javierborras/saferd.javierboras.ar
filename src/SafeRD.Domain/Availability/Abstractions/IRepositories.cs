using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Domain.Abstractions;

public interface IDeviceRepository
{
    Task<IReadOnlyList<CanaryDevice>> GetAllAsync(CancellationToken cancellationToken);
    Task<CanaryDevice?> GetByIdAsync(string id, CancellationToken cancellationToken);
    Task UpsertAsync(CanaryDevice device, CancellationToken cancellationToken);
    Task UpdateStatusAsync(string id, CanaryStatus status, string? exclusionReason, CancellationToken cancellationToken);
}

public interface IEventRepository
{
    Task AppendAsync(string eventType, string severity, string message, string? details, DateTimeOffset timestampUtc, CancellationToken cancellationToken);
    Task<IReadOnlyList<MonitorEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<MonitorEvent>> GetSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken);
}

public interface IStateRepository
{
    Task<PersistedMonitorState> GetAsync(CancellationToken cancellationToken);
    Task SaveAsync(PersistedMonitorState expected, PersistedMonitorState state, CancellationToken cancellationToken);
}
