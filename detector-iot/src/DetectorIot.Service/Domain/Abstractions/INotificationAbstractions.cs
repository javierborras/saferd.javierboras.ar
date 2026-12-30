using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Domain.Abstractions;

public interface INotificationChannel
{
    string ChannelName { get; }
    bool IsEnabled { get; }
    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken);
}

public interface INotificationDispatcher
{
    Task DispatchAsync(NotificationMessage message, CancellationToken cancellationToken);
}
