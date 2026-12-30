using DetectorIot.Service.Application;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Tests;

public sealed class PortWatchIntegrationServiceTests
{
    [Fact]
    public async Task Ingest_Warning_AppendsEventAndNotifies()
    {
        var events = new FakeEvents();
        var notifications = new FakeNotifications();
        var service = new PortWatchIntegrationService(
            new FakeClient(),
            events,
            notifications,
            new FakeClock());

        await service.IngestAsync(
            new PortWatchIngestRequest(
                DateTimeOffset.Parse("2026-12-29T22:00:00Z"),
                "ConnectionOpened",
                "Critical",
                3389,
                "Conexión nueva 203.0.113.10:50000 → :3389",
                "TermService"),
            CancellationToken.None);

        Assert.Single(events.Items);
        Assert.Equal("PORT_CONNECTIONOPENED", events.Items[0].EventType);
        Assert.Single(notifications.Items);
        Assert.Equal(NotificationKind.PortWatchAlert, notifications.Items[0].Kind);
    }

    [Fact]
    public async Task Ingest_Info_DoesNotNotify()
    {
        var notifications = new FakeNotifications();
        var service = new PortWatchIntegrationService(
            new FakeClient(),
            new FakeEvents(),
            notifications,
            new FakeClock());

        await service.IngestAsync(
            new PortWatchIngestRequest(
                DateTimeOffset.UtcNow,
                "ConnectionClosed",
                "Info",
                3389,
                "cerrada",
                null),
            CancellationToken.None);

        Assert.Empty(notifications.Items);
    }

    private sealed class FakeClock : ISystemClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.Parse("2026-12-29T22:00:00Z");
        public DateTimeOffset LocalNow => UtcNow;
    }

    private sealed class FakeClient : IPortWatchClient
    {
        public Task<PortWatchStatusDto> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new PortWatchStatusDto(false, "n/a", null, false, 0, 0, 0, [], [], [], []));
    }

    private sealed class FakeEvents : IEventRepository
    {
        public List<MonitorEvent> Items { get; } = [];

        public Task AppendAsync(string eventType, string severity, string message, string? details, DateTimeOffset timestampUtc, CancellationToken cancellationToken)
        {
            Items.Add(new MonitorEvent(Items.Count + 1, timestampUtc, eventType, severity, message, details));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<MonitorEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MonitorEvent>>(Items);

        public Task<IReadOnlyList<MonitorEvent>> GetSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MonitorEvent>>(Items);
    }

    private sealed class FakeNotifications : INotificationDispatcher
    {
        public List<NotificationMessage> Items { get; } = [];

        public Task DispatchAsync(NotificationMessage message, CancellationToken cancellationToken)
        {
            Items.Add(message);
            return Task.CompletedTask;
        }
    }
}
