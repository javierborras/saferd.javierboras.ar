using System.Net;
using System.Text.Json;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Notifications;

/// <summary>
/// Open/Closed Principle: adds native Android/Web Push (VAPID) notifications as a new INotificationChannel
/// without modifying any monitoring or orchestration logic.
/// </summary>
public sealed class WebPushNotificationChannel : INotificationChannel
{
    private readonly IVapidKeyProvider _vapidKeyProvider;
    private readonly IPushSubscriptionRepository _subscriptionRepository;
    private readonly IApiTokenProvider _apiTokenProvider;
    private readonly IOptionsMonitor<MonitorOptions> _monitorOptions;
    private readonly IOptionsMonitor<CloudHeartbeatOptions> _cloudOptions;
    private readonly ILogger<WebPushNotificationChannel> _logger;

    private readonly Func<HttpClient> _createClient;

    public WebPushNotificationChannel(
        Func<HttpClient> createClient,
        IVapidKeyProvider vapidKeyProvider,
        IPushSubscriptionRepository subscriptionRepository,
        IApiTokenProvider apiTokenProvider,
        IOptionsMonitor<MonitorOptions> monitorOptions,
        IOptionsMonitor<CloudHeartbeatOptions> cloudOptions,
        ILogger<WebPushNotificationChannel> logger)
    {
        _vapidKeyProvider = vapidKeyProvider;
        _subscriptionRepository = subscriptionRepository;
        _apiTokenProvider = apiTokenProvider;
        _monitorOptions = monitorOptions;
        _cloudOptions = cloudOptions;
        _logger = logger;
        _createClient = createClient;
    }

    public string ChannelName => "WebPush";
    public bool IsEnabled => true;

    public async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        var subscriptions = await _subscriptionRepository.GetAllAsync(cancellationToken);
        if (subscriptions.Count == 0)
        {
            throw new InvalidOperationException("No hay dispositivos suscriptos a WebPush. Abrí la app en el celular y tocá 'Activar Push'.");
        }

        var keys = await _vapidKeyProvider.GetOrCreateKeysAsync(cancellationToken);
        var vapidAuth = new VapidAuthentication(keys.PublicKey, keys.PrivateKey)
        {
            Subject = keys.Subject
        };

        using var httpClient = _createClient();
        var client = new PushServiceClient(httpClient)
        {
            DefaultAuthentication = vapidAuth
        };

        var isOutage = message.Kind is NotificationKind.OutageDetected or NotificationKind.OutageReminder or NotificationKind.PortWatchAlert;
        var ackToken = isOutage ? await _apiTokenProvider.GetOrCreateTokenAsync(cancellationToken) : null;
        var ackUrls = new List<string>();
        var homeBase = _monitorOptions.CurrentValue.PublicBaseUrl?.Trim().TrimEnd('/');
        if (isOutage && !string.IsNullOrWhiteSpace(homeBase))
            ackUrls.Add($"{homeBase}/api/outage/ack");
        var cloudOpts = _cloudOptions.CurrentValue;
        var cloudBase = cloudOpts.BaseUrl?.Trim().TrimEnd('/');
        if (isOutage && cloudOpts.Enabled && !string.IsNullOrWhiteSpace(cloudBase))
            ackUrls.Add($"{cloudBase}/api/iot/ack");

        var payloadJson = JsonSerializer.Serialize(new
        {
            title = message.Subject,
            body = SummarizeBody(message.Body),
            kind = message.Kind.ToString(),
            tag = isOutage ? "detector-iot-outage" : "detector-iot-status",
            url = "/mobile.html",
            fallbackUrl = "/mobile.html?ack=1",
            canAck = isOutage,
            ackToken,
            ackUrls,
            alertSequence = message.AlertSequence,
            timestampUtc = message.CreatedUtc
        });

        var pushMessage = new PushMessage(payloadJson)
        {
            Urgency = message.Kind == NotificationKind.DailyHealthReport
                ? PushMessageUrgency.Normal
                : PushMessageUrgency.High,
            TimeToLive = 3600
        };

        int deliveredCount = 0;
        var errors = new List<string>();

        foreach (var sub in subscriptions)
        {
            var webPushSub = new PushSubscription
            {
                Endpoint = sub.Endpoint,
                Keys = new Dictionary<string, string>
                {
                    ["p256dh"] = sub.P256dh,
                    ["auth"] = sub.Auth
                }
            };

            try
            {
                await client.RequestPushMessageDeliveryAsync(webPushSub, pushMessage, cancellationToken);
                deliveredCount++;
                _logger.LogInformation("Push enviado a dispositivo '{Label}' ({Kind})", sub.DeviceLabel ?? "Android", message.Kind);
            }
            catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                _logger.LogInformation("Suscripción Push expirada ({Status}), eliminando endpoint.", ex.StatusCode);
                await _subscriptionRepository.DeleteByEndpointAsync(sub.Endpoint, cancellationToken);
                errors.Add($"Suscripción expirada eliminada (HTTP {(int)ex.StatusCode} {ex.StatusCode})");
            }
            catch (PushServiceClientException ex)
            {
                var bodySnippet = string.IsNullOrWhiteSpace(ex.Body)
                    ? string.Empty
                    : (ex.Body.Length > 180 ? ex.Body[..177] + "..." : ex.Body.Trim());
                var detail = string.IsNullOrWhiteSpace(bodySnippet)
                    ? $"HTTP {(int)ex.StatusCode} ({ex.StatusCode})"
                    : $"HTTP {(int)ex.StatusCode} ({ex.StatusCode}): {bodySnippet}";
                _logger.LogWarning(ex, "Error FCM/Push enviando a '{Label}': {Detail}", sub.DeviceLabel ?? "Android", detail);
                errors.Add(detail);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error enviando Push a '{Label}'", sub.DeviceLabel ?? "Android");
                errors.Add(ex.Message);
            }
        }

        if (deliveredCount == 0)
        {
            throw new InvalidOperationException($"No se pudo entregar WebPush a ningún dispositivo: {string.Join(" | ", errors)}");
        }
    }

    private static string SummarizeBody(string body)
    {
        var compact = string.Join(" | ",
            body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .Take(4));

        return compact.Length > 240 ? compact[..237] + "..." : compact;
    }
}
