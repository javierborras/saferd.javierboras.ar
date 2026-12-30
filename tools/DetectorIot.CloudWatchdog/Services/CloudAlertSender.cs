using System.Net;
using System.Net.Mail;
using System.Text.Json;
using DetectorIot.CloudWatchdog.Configuration;
using DetectorIot.CloudWatchdog.Models;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Options;

namespace DetectorIot.CloudWatchdog.Services;

public sealed class CloudAlertSender
{
    private readonly IOptionsMonitor<SmtpOptions> _smtpOptions;
    private readonly IOptionsMonitor<WatchdogOptions> _watchdogOptions;
    private readonly ILogger<CloudAlertSender> _logger;

    public CloudAlertSender(
        IOptionsMonitor<SmtpOptions> smtpOptions,
        IOptionsMonitor<WatchdogOptions> watchdogOptions,
        ILogger<CloudAlertSender> logger)
    {
        _smtpOptions = smtpOptions;
        _watchdogOptions = watchdogOptions;
        _logger = logger;
    }

    public async Task<bool> SendWebPushAsync(
        VapidSyncDto? vapid,
        IReadOnlyList<PushSubscriptionDto> subscriptions,
        string title,
        string body,
        string kind,
        bool canAck,
        string? ackToken,
        string? homePublicBaseUrl,
        CancellationToken ct)
    {
        if (vapid is null || string.IsNullOrWhiteSpace(vapid.PublicKey) || string.IsNullOrWhiteSpace(vapid.PrivateKey))
        {
            _logger.LogWarning("WebPush cloud omitido: faltan claves VAPID sincronizadas.");
            return false;
        }

        if (subscriptions.Count == 0)
        {
            _logger.LogWarning("WebPush cloud omitido: no hay suscripciones Push sincronizadas.");
            return false;
        }

        var selfBase = _watchdogOptions.CurrentValue.PublicSelfUrl.Trim().TrimEnd('/');
        var ackUrls = new List<string>();
        if (canAck)
        {
            ackUrls.Add($"{selfBase}/api/iot/ack");
            if (!string.IsNullOrWhiteSpace(homePublicBaseUrl))
                ackUrls.Add($"{homePublicBaseUrl.Trim().TrimEnd('/')}/api/outage/ack");
        }

        var isUrgent = kind is "OutageDetected" or "OutageReminder";
        var payloadJson = JsonSerializer.Serialize(new
        {
            title,
            body,
            kind,
            tag = isUrgent ? "detector-iot-outage" : "detector-iot-status",
            url = $"{selfBase}/iot",
            fallbackUrl = $"{selfBase}/iot?ack=1",
            canAck,
            ackToken,
            ackUrls,
            timestampUtc = DateTimeOffset.UtcNow
        });

        var pushMessage = new PushMessage(payloadJson)
        {
            Urgency = PushMessageUrgency.High,
            TimeToLive = 3600
        };

        var vapidAuth = new VapidAuthentication(vapid.PublicKey, vapid.PrivateKey)
        {
            Subject = string.IsNullOrWhiteSpace(vapid.Subject) ? "mailto:admin@detector-iot.local" : vapid.Subject
        };

        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var client = new PushServiceClient(httpClient)
        {
            DefaultAuthentication = vapidAuth
        };

        bool anySent = false;
        foreach (var sub in subscriptions)
        {
            try
            {
                var webSub = new PushSubscription
                {
                    Endpoint = sub.Endpoint,
                    Keys = new Dictionary<string, string>
                    {
                        ["p256dh"] = sub.P256dh,
                        ["auth"] = sub.Auth
                    }
                };
                await client.RequestPushMessageDeliveryAsync(webSub, pushMessage, ct);
                anySent = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Cloud WebPush falló para '{Label}'.", sub.DeviceLabel ?? "Android");
            }
        }

        return anySent;
    }

    public async Task<bool> SendEmailAsync(string subject, string body, CancellationToken ct)
    {
        var smtp = _smtpOptions.CurrentValue;
        if (!smtp.IsConfigured)
        {
            _logger.LogWarning("SMTP cloud omitido: sin configuración completa.");
            return false;
        }

        try
        {
            using var client = new SmtpClient(smtp.Host, smtp.Port)
            {
                EnableSsl = smtp.EnableSsl,
                Timeout = smtp.TimeoutMs,
                Credentials = new NetworkCredential(smtp.Username, smtp.Password)
            };

            using var mail = new MailMessage(smtp.FromAddress, smtp.ToAddress, subject, body)
            {
                IsBodyHtml = false
            };

            await client.SendMailAsync(mail, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error enviando email SMTP desde Cloud Watchdog.");
            return false;
        }
    }
}
