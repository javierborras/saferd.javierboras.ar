using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Notifications;

public sealed class NotificationDispatcher : INotificationDispatcher
{
    private readonly IEnumerable<INotificationChannel> _channels;
    private readonly IOptionsMonitor<SmtpOptions> _smtpOptions;
    private readonly IEventRepository _eventRepository;
    private readonly ISystemClock _clock;
    private readonly ILogger<NotificationDispatcher> _logger;

    public NotificationDispatcher(
        IEnumerable<INotificationChannel> channels,
        IOptionsMonitor<SmtpOptions> smtpOptions,
        IEventRepository eventRepository,
        ISystemClock clock,
        ILogger<NotificationDispatcher> logger)
    {
        _channels = channels;
        _smtpOptions = smtpOptions;
        _eventRepository = eventRepository;
        _clock = clock;
        _logger = logger;
    }

    public async Task DispatchAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        var enabledChannels = _channels
            .Where(c => c.IsEnabled &&
                        (string.IsNullOrWhiteSpace(message.TargetChannel) ||
                         string.Equals(c.ChannelName, message.TargetChannel, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (enabledChannels.Count == 0)
        {
            _logger.LogWarning("No hay canales de notificación habilitados para enviar: {Subject}", message.Subject);
            return;
        }

        var maxRetries = Math.Max(1, _smtpOptions.CurrentValue.MaxRetries);
        var retryDelay = TimeSpan.FromSeconds(Math.Max(2, _smtpOptions.CurrentValue.RetryDelaySeconds));

        foreach (var channel in enabledChannels)
        {
            Exception? lastError = null;
            for (var attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    await channel.SendAsync(message, cancellationToken);
                    await _eventRepository.AppendAsync(
                        "NOTIFICATION_SENT",
                        "Info",
                        $"[{channel.ChannelName}] {message.Subject}",
                        null,
                        _clock.UtcNow,
                        cancellationToken);
                    lastError = null;
                    break;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    _logger.LogWarning(ex, "Fallo intento {Attempt}/{Max} enviando por {Channel}: {Subject}",
                        attempt, maxRetries, channel.ChannelName, message.Subject);

                    if (attempt < maxRetries)
                    {
                        await Task.Delay(retryDelay, cancellationToken);
                    }
                }
            }

            if (lastError is not null)
            {
                _logger.LogError(lastError, "No se pudo enviar notificación por {Channel} tras {Max} intentos: {Subject}",
                    channel.ChannelName, maxRetries, message.Subject);
                await _eventRepository.AppendAsync(
                    "NOTIFICATION_FAILED",
                    "Error",
                    $"[{channel.ChannelName}] Falló envío: {message.Subject}",
                    lastError.Message,
                    _clock.UtcNow,
                    cancellationToken);
            }
        }
    }
}
