using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Application;

public sealed class PortWatchIntegrationService : IPortWatchIntegrationService
{
    private readonly IPortWatchClient _client;
    private readonly IEventRepository _events;
    private readonly INotificationDispatcher _notifications;
    private readonly ISystemClock _clock;

    public PortWatchIntegrationService(
        IPortWatchClient client,
        IEventRepository events,
        INotificationDispatcher notifications,
        ISystemClock clock)
    {
        _client = client;
        _events = events;
        _notifications = notifications;
        _clock = clock;
    }

    public Task<PortWatchStatusDto> GetStatusAsync(CancellationToken cancellationToken) =>
        _client.GetStatusAsync(cancellationToken);

    public async Task IngestAsync(PortWatchIngestRequest request, CancellationToken cancellationToken)
    {
        var timestamp = request.TimestampUtc == default ? _clock.UtcNow : request.TimestampUtc;
        var severity = NormalizeSeverity(request.Severity);

        await _events.AppendAsync(
            "PORT_" + request.Kind.ToUpperInvariant(),
            severity,
            request.Message,
            request.Details,
            timestamp,
            cancellationToken);

        if (severity is not ("Warning" or "Critical" or "Error"))
        {
            return;
        }

        await _notifications.DispatchAsync(
            new NotificationMessage(
                NotificationKind.PortWatchAlert,
                $"[Port Watch] {request.Message}",
                $"{request.Message}\nPuerto: {request.LocalPort}\n{request.Details}\nHora UTC: {timestamp:O}",
                timestamp),
            cancellationToken);
    }

    private static string NormalizeSeverity(string severity) =>
        severity.Trim() switch
        {
            "Critical" => "Critical",
            "Warning" => "Warning",
            "Error" => "Error",
            _ => "Info"
        };
}
