using DetectorIot.CloudWatchdog.Configuration;
using DetectorIot.CloudWatchdog.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.CloudWatchdog.Services;

public sealed class WatchdogEvaluator
{
    private readonly WatchdogStateStore _store;
    private readonly CloudAlertSender _alerts;
    private readonly IOptionsMonitor<WatchdogOptions> _options;
    private readonly ILogger<WatchdogEvaluator> _logger;

    public WatchdogEvaluator(
        WatchdogStateStore store,
        CloudAlertSender alerts,
        IOptionsMonitor<WatchdogOptions> options,
        ILogger<WatchdogEvaluator> logger)
    {
        _store = store;
        _alerts = alerts;
        _options = options;
        _logger = logger;
    }

    private sealed record PendingAction(
        string Kind,
        string Title,
        string Body,
        bool SendPush,
        bool SendEmail,
        bool CanAck,
        VapidSyncDto? Vapid,
        List<PushSubscriptionDto> Subscriptions,
        string? AckToken,
        string? HomePublicBaseUrl,
        int AlertSeq);

    public async Task EvaluateAsync(CancellationToken ct)
    {
        var opts = _options.CurrentValue;
        var now = DateTimeOffset.UtcNow;
        var threshold = TimeSpan.FromSeconds(Math.Max(60, opts.DeadManThresholdSeconds));
        var pushInterval = TimeSpan.FromMinutes(Math.Max(1, opts.PushReminderMinutes));
        var emailInterval = TimeSpan.FromMinutes(Math.Max(1, opts.EmailReminderMinutes));
        var selfBase = opts.PublicSelfUrl.Trim().TrimEnd('/');

        var action = await _store.MutateAsync<PendingAction?>(state =>
        {
            if (!state.HasReceivedHeartbeat || !state.LastHeartbeatUtc.HasValue)
                return null;

            var elapsed = now - state.LastHeartbeatUtc.Value;
            if (elapsed < threshold)
                return null;

            var newlyLost = !state.IsConnectionLost;
            if (newlyLost)
            {
                state.IsConnectionLost = true;
                state.ConnectionLostStartedUtc = state.LastHeartbeatUtc.Value;
                state.QuietInfoPushSentForCurrentLoss = false;
                state.AddEvent(
                    "CONNECTION_LOST",
                    "Critical",
                    $"Sin latido de {state.MachineName ?? "casa"} hace {FormatDuration(elapsed)}. Posible corte de internet/luz o router apagado.",
                    now);
            }

            if (state.IsEffectiveAcknowledged)
            {
                if (!state.QuietInfoPushSentForCurrentLoss)
                {
                    state.QuietInfoPushSentForCurrentLoss = true;
                    return new PendingAction(
                        Kind: "Info",
                        Title: "📡 Router de casa sin conexión (ya confirmado)",
                        Body: $"Corte ya confirmado ({state.OutageAcknowledgedByOrCloud()}). MonsterASP seguirá esperando y avisará al volver.",
                        SendPush: true,
                        SendEmail: false,
                        CanAck: false,
                        Vapid: state.Vapid,
                        Subscriptions: state.PushSubscriptions.ToList(),
                        AckToken: state.SyncedApiToken,
                        HomePublicBaseUrl: state.HomePublicBaseUrl,
                        AlertSeq: 0);
                }
                return null;
            }

            bool duePush = state.LastCloudPushAlertUtc is null || (now - state.LastCloudPushAlertUtc.Value) >= pushInterval;
            bool dueEmail = state.LastCloudEmailAlertUtc is null || (now - state.LastCloudEmailAlertUtc.Value) >= emailInterval;

            if (!duePush && !dueEmail)
                return null;

            if (duePush)
            {
                state.CloudPushAlertCount++;
                state.LastCloudPushAlertUtc = now;
            }
            if (dueEmail)
            {
                state.CloudEmailAlertCount++;
                state.LastCloudEmailAlertUtc = now;
            }

            var seq = Math.Max(state.CloudPushAlertCount, state.CloudEmailAlertCount);
            var elapsedStr = FormatDuration(elapsed);
            var tokenFrag = !string.IsNullOrWhiteSpace(state.SyncedApiToken)
                ? $"#token={Uri.EscapeDataString(state.SyncedApiToken)}"
                : "";
            var ackLink = $"{selfBase}/iot?ack=1{tokenFrag}";

            var emailBody = $"""
                ALERTA CLOUD (Dead-Man's Switch): SIN SEÑAL DE TU CASA

                Equipo monitor   : {state.MachineName ?? "Casa"}
                Último latido    : {state.LastHeartbeatUtc.Value.ToOffset(TimeSpan.FromHours(-3)):yyyy-MM-dd HH:mm:ss} (ART)
                Tiempo sin señal : {elapsedStr}
                Último estado    : {state.HomeState} ({state.HomeHealthLabel})
                Canarios activos : {state.HomeActiveCanaries}

                Silenciar alertas (1 click):
                {ackLink}

                MonsterASP continuará avisando (Push c/{opts.PushReminderMinutes}m, Email c/{opts.EmailReminderMinutes}m) hasta que confirmes "Entendido" o regrese el latido de tu PC.
                """;

            return new PendingAction(
                Kind: newlyLost ? "OutageDetected" : "OutageReminder",
                Title: $"[CLOUD #{seq}] Sin señal de casa ({elapsedStr})",
                Body: dueEmail ? emailBody : $"Sin latido de casa hace {elapsedStr}. Último estado: {state.HomeState}. Tocá 'Entendido' para silenciar.",
                SendPush: duePush,
                SendEmail: dueEmail,
                CanAck: true,
                Vapid: state.Vapid,
                Subscriptions: state.PushSubscriptions.ToList(),
                AckToken: state.SyncedApiToken,
                HomePublicBaseUrl: state.HomePublicBaseUrl,
                AlertSeq: seq);
        }, ct);

        if (action is null)
            return;

        if (action.SendPush)
        {
            var pushOk = await _alerts.SendWebPushAsync(
                action.Vapid,
                action.Subscriptions,
                action.Title,
                action.Kind == "Info" ? action.Body : $"Sin señal de casa. Tocá 'Entendido' para silenciar.",
                action.Kind,
                action.CanAck,
                action.AckToken,
                action.HomePublicBaseUrl,
                ct);

            await _store.MutateAsync(s =>
            {
                s.AddEvent(pushOk ? "CLOUD_PUSH_SENT" : "CLOUD_PUSH_FAILED", pushOk ? "Warning" : "Error", action.Title, DateTimeOffset.UtcNow);
                return 0;
            }, ct);
        }

        if (action.SendEmail)
        {
            var mailOk = await _alerts.SendEmailAsync(action.Title + " - Detector IoT Cloud", action.Body, ct);
            await _store.MutateAsync(s =>
            {
                s.AddEvent(mailOk ? "CLOUD_EMAIL_SENT" : "CLOUD_EMAIL_FAILED", mailOk ? "Warning" : "Error", action.Title, DateTimeOffset.UtcNow);
                return 0;
            }, ct);
            _logger.LogInformation("Email Cloud enviado ({Ok}): {Title}", mailOk, action.Title);
        }
    }

    public async Task NotifyConnectionRestoredAsync(string machineName, TimeSpan downtime, bool homeJustRecovered, VapidSyncDto? vapid, List<PushSubscriptionDto> subs, CancellationToken ct)
    {
        if (homeJustRecovered)
        {
            // Home PC is already sending its own PowerRecovered notification.
            return;
        }

        var durationStr = FormatDuration(downtime);
        var title = "[CLOUD OK] Volvió la conexión con casa";
        var body = $"El equipo {machineName} volvió a enviar latidos tras {durationStr} sin señal.";

        await _alerts.SendWebPushAsync(vapid, subs, title, body, "PowerRecovered", false, null, null, ct);
        await _alerts.SendEmailAsync(title + " - Detector IoT Cloud", body, ct);
        await _store.MutateAsync(s =>
        {
            s.AddEvent("CLOUD_RECOVERY_SENT", "Info", body, DateTimeOffset.UtcNow);
            return 0;
        }, ct);
    }

    public static string FormatDuration(TimeSpan d)
    {
        if (d.TotalHours >= 1) return $"{(int)d.TotalHours}h {d.Minutes}m";
        if (d.TotalMinutes >= 1) return $"{d.Minutes}m {d.Seconds}s";
        return $"{Math.Max(0, (int)d.TotalSeconds)}s";
    }
}

internal static class WatchdogStateExtensions
{
    public static string OutageAcknowledgedByOrCloud(this WatchdogState s) =>
        !string.IsNullOrWhiteSpace(s.HomeOutageAcknowledgedBy) ? s.HomeOutageAcknowledgedBy :
        !string.IsNullOrWhiteSpace(s.CloudAckBy) ? s.CloudAckBy : "Usuario";
}
