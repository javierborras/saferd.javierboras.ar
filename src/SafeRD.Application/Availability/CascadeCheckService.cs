using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class CascadeCheckService : ICascadeCheckService
{
    private readonly IDeviceRepository _deviceRepository;
    private readonly IStateRepository _stateRepository;
    private readonly IEventRepository _eventRepository;
    private readonly ICanaryQueueSelector _queueSelector;
    private readonly ICanaryProbe _probe;
    private readonly IGatewayGuard _gatewayGuard;
    private readonly IOutageStateMachine _stateMachine;
    private readonly INotificationDispatcher _notifications;
    private readonly IPowerPolicyManager _powerPolicy;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly IOptionsMonitor<CloudHeartbeatOptions> _cloudOptions;
    private readonly ICloudHeartbeatService? _cloudHeartbeat;
    private readonly ILogger<CascadeCheckService> _logger;

    public CascadeCheckService(
        IDeviceRepository deviceRepository,
        IStateRepository stateRepository,
        IEventRepository eventRepository,
        ICanaryQueueSelector queueSelector,
        ICanaryProbe probe,
        IGatewayGuard gatewayGuard,
        IOutageStateMachine stateMachine,
        INotificationDispatcher notifications,
        IPowerPolicyManager powerPolicy,
        ISystemClock clock,
        IOptionsMonitor<MonitorOptions> options,
        ILogger<CascadeCheckService> logger,
        IOptionsMonitor<CloudHeartbeatOptions>? cloudOptions = null,
        ICloudHeartbeatService? cloudHeartbeat = null)
    {
        _deviceRepository = deviceRepository;
        _stateRepository = stateRepository;
        _eventRepository = eventRepository;
        _queueSelector = queueSelector;
        _probe = probe;
        _gatewayGuard = gatewayGuard;
        _stateMachine = stateMachine;
        _notifications = notifications;
        _powerPolicy = powerPolicy;
        _clock = clock;
        _options = options;
        _logger = logger;
        _cloudOptions = cloudOptions ?? new StaticFallbackOptionsMonitor<CloudHeartbeatOptions>(new CloudHeartbeatOptions());
        _cloudHeartbeat = cloudHeartbeat;
    }

    public async Task<CascadeCheckOutcome> RunCascadeCheckAsync(CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        var now = _clock.UtcNow;

        var persisted = await _stateRepository.GetAsync(cancellationToken);
        var previousState = persisted.State;

        var allDevices = await _deviceRepository.GetAllAsync(cancellationToken);
        var queue = _queueSelector.BuildPriorityQueue(allDevices);
        var thresholdK = _queueSelector.ComputeEffectiveThreshold(queue.Count);

        var attempts = new List<CascadeAttempt>();
        var probedDevices = new List<CanaryDevice>();
        int upCount = 0;
        int downCount = 0;

        bool isOutageMode = previousState is MonitorState.Outage or MonitorState.Recovering;
        int requiredRecoveries = Math.Min(Math.Max(1, opts.RecoveryCanariesRequired), queue.Count);

        // Cascade through the priority queue #1 -> #2 -> ... -> K
        for (var i = 0; i < thresholdK; i++)
        {
            var device = queue[i];
            probedDevices.Add(device);

            var result = await _probe.ProbeAsync(device.IpAddress, device.PreferredTcpPort, opts.ProbeTimeoutMs, cancellationToken);
            if (result.IsUp)
            {
                upCount++;
                _queueSelector.RecordProbeSuccess(device, result, _clock.UtcNow);
            }
            else
            {
                downCount++;
                _queueSelector.RecordProbeFailure(device, result, _clock.UtcNow);
            }

            await _deviceRepository.UpsertAsync(device, cancellationToken);

            attempts.Add(new CascadeAttempt(
                i + 1,
                device.Id,
                device.IpAddress,
                device.Hostname,
                result.IsUp,
                result.Detail,
                result.RttMs));

            // Short-circuit: in normal mode, 1 UP canary proves power is ON
            if (!isOutageMode && upCount >= 1)
            {
                break;
            }

            // Short-circuit: in outage mode, stop once enough canaries confirm power recovery
            if (isOutageMode && upCount >= requiredRecoveries)
            {
                break;
            }
        }

        // Check gateway reachability if we had zero UP responses (or if recovering from NetworkDown)
        bool gatewayUp = true;
        string? gatewayIp = opts.GatewayIp;
        if (upCount == 0 || previousState == MonitorState.NetworkDown)
        {
            var gw = await _gatewayGuard.CheckGatewayAsync(cancellationToken);
            gatewayUp = gw.IsReachable;
            gatewayIp = gw.GatewayIp;
        }

        // Rapid confirmation pass before declaring an outage (avoids transient Wi-Fi hiccups without waiting 10 min)
        bool fastConfirmFailed = false;
        if (!isOutageMode && gatewayUp && upCount == 0 && downCount >= thresholdK && queue.Count >= Math.Max(1, opts.MinimumCanariesForOutage))
        {
            _logger.LogWarning("Los primeros {K} canarios fallaron y el gateway ({Gw}) responde UP. Esperando {Sec}s para re-confirmación rápida...",
                thresholdK, gatewayIp, opts.FastConfirmDelaySeconds);

            if (opts.FastConfirmDelaySeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(opts.FastConfirmDelaySeconds), cancellationToken);
            }

            // Re-check gateway + same K canaries
            var gwConfirm = await _gatewayGuard.CheckGatewayAsync(cancellationToken);
            gatewayUp = gwConfirm.IsReachable;
            gatewayIp = gwConfirm.GatewayIp;

            if (gatewayUp)
            {
                bool anyUpOnConfirm = false;
                foreach (var device in probedDevices)
                {
                    var retryResult = await _probe.ProbeAsync(device.IpAddress, device.PreferredTcpPort, opts.ProbeTimeoutMs, cancellationToken);
                    if (retryResult.IsUp)
                    {
                        anyUpOnConfirm = true;
                        upCount++;
                        _queueSelector.RecordProbeSuccess(device, retryResult, _clock.UtcNow);
                        await _deviceRepository.UpsertAsync(device, cancellationToken);
                        break;
                    }
                }

                fastConfirmFailed = !anyUpOnConfirm;
            }
        }

        var transition = _stateMachine.EvaluateCascadeResult(
            previousState,
            gatewayUp,
            queue.Count,
            thresholdK,
            upCount,
            downCount,
            fastConfirmFailed);

        var checkTimestamp = _clock.UtcNow;
        var outageStartedUtc = persisted.OutageStartedUtc;
        var outageAcknowledgedUtc = persisted.OutageAcknowledgedUtc;
        var outageAcknowledgedBy = persisted.OutageAcknowledgedBy;
        var lastPushAlertUtc = persisted.LastPushAlertUtc;
        var lastEmailAlertUtc = persisted.LastEmailAlertUtc;
        var pushAlertCount = persisted.PushAlertCount;
        var emailAlertCount = persisted.EmailAlertCount;
        var lastRecoveryUtc = persisted.LastRecoveryUtc;
        var previousPowerSchemeGuid = persisted.PreviousPowerSchemeGuid;
        PowerPolicyActionResult? powerAction = null;

        bool sendPushReminder = false;
        bool sendEmailReminder = false;

        if (transition.ShouldTriggerOutageAlert)
        {
            outageStartedUtc = checkTimestamp;
            outageAcknowledgedUtc = null;
            outageAcknowledgedBy = null;
            lastPushAlertUtc = checkTimestamp;
            lastEmailAlertUtc = checkTimestamp;
            pushAlertCount = 1;
            emailAlertCount = 1;
            powerAction = await _powerPolicy.SwitchToPowerSaverAsync(cancellationToken);
            if (powerAction.Changed && !string.IsNullOrWhiteSpace(powerAction.PreviousSchemeGuid))
            {
                previousPowerSchemeGuid = powerAction.PreviousSchemeGuid;
            }
            if (_powerPolicy.IsEnabled)
            {
                await _eventRepository.AppendAsync("POWER_POLICY", powerAction.Succeeded ? "Info" : "Warning", powerAction.Detail, null, checkTimestamp, cancellationToken);
            }
        }
        else if (transition.ShouldTriggerRecoveryAlert)
        {
            outageStartedUtc = null;
            outageAcknowledgedUtc = null;
            outageAcknowledgedBy = null;
            lastPushAlertUtc = null;
            lastEmailAlertUtc = null;
            pushAlertCount = 0;
            emailAlertCount = 0;
            lastRecoveryUtc = checkTimestamp;
            powerAction = await _powerPolicy.RestorePreviousSchemeAsync(previousPowerSchemeGuid, cancellationToken);
            previousPowerSchemeGuid = null;
            if (_powerPolicy.IsEnabled)
            {
                await _eventRepository.AppendAsync("POWER_POLICY", powerAction.Succeeded ? "Info" : "Warning", powerAction.Detail, null, checkTimestamp, cancellationToken);
            }
        }
        else if (transition.NextState is MonitorState.Outage or MonitorState.Recovering)
        {
            outageStartedUtc ??= checkTimestamp;
            if (!outageAcknowledgedUtc.HasValue && gatewayUp)
            {
                if (opts.OutagePushReminderMinutes > 0 &&
                    (lastPushAlertUtc is null || (checkTimestamp - lastPushAlertUtc.Value) >= TimeSpan.FromMinutes(opts.OutagePushReminderMinutes)))
                {
                    pushAlertCount++;
                    lastPushAlertUtc = checkTimestamp;
                    sendPushReminder = true;
                }

                if (opts.OutageEmailReminderMinutes > 0 &&
                    (lastEmailAlertUtc is null || (checkTimestamp - lastEmailAlertUtc.Value) >= TimeSpan.FromMinutes(opts.OutageEmailReminderMinutes)))
                {
                    emailAlertCount++;
                    lastEmailAlertUtc = checkTimestamp;
                    sendEmailReminder = true;
                }
            }
        }
        else if (transition.NextState == MonitorState.Online)
        {
            // Self-heal any orphaned outage metadata (e.g. from older Outage->NetworkDown->Online bug)
            outageStartedUtc = null;
            outageAcknowledgedUtc = null;
            outageAcknowledgedBy = null;
            lastPushAlertUtc = null;
            lastEmailAlertUtc = null;
            pushAlertCount = 0;
            emailAlertCount = 0;

            // Invariant: whenever energy is Online, ensure Windows is not stuck in Power saver.
            if (_powerPolicy.IsEnabled)
            {
                var (activeGuid, _) = await _powerPolicy.GetActiveSchemeAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(activeGuid) &&
                    !string.IsNullOrWhiteSpace(opts.PowerSaverSchemeGuid) &&
                    string.Equals(activeGuid.Trim(), opts.PowerSaverSchemeGuid.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    powerAction = await _powerPolicy.RestorePreviousSchemeAsync(previousPowerSchemeGuid, cancellationToken);
                    await _eventRepository.AppendAsync(
                        "POWER_POLICY",
                        powerAction.Succeeded ? "Info" : "Warning",
                        $"Auto-restauración al detectar energía normal: {powerAction.Detail}",
                        null,
                        checkTimestamp,
                        cancellationToken);
                }
            }

            previousPowerSchemeGuid = null;
        }

        var updatedPersisted = persisted with
        {
            State = transition.NextState,
            OutageStartedUtc = outageStartedUtc,
            LastCheckUtc = checkTimestamp,
            LastCheckSummary = transition.Reason,
            PreviousPowerSchemeGuid = previousPowerSchemeGuid,
            OutageAcknowledgedUtc = outageAcknowledgedUtc,
            OutageAcknowledgedBy = outageAcknowledgedBy,
            LastPushAlertUtc = lastPushAlertUtc,
            LastEmailAlertUtc = lastEmailAlertUtc,
            PushAlertCount = pushAlertCount,
            EmailAlertCount = emailAlertCount,
            LastRecoveryUtc = lastRecoveryUtc
        };
        await _stateRepository.SaveAsync(persisted, updatedPersisted, cancellationToken);

        var severity = transition.NextState switch
        {
            MonitorState.Outage => "Critical",
            MonitorState.Suspect or MonitorState.NetworkDown => "Warning",
            _ => "Info"
        };

        var eventType = transition.ShouldTriggerOutageAlert
            ? "OUTAGE_DETECTED"
            : transition.ShouldTriggerRecoveryAlert
                ? "POWER_RECOVERED"
                : "CASCADE_CHECK";

        var detailText = string.Join(" | ", attempts.Select(a => $"#{a.QueuePosition} {a.IpAddress}={(a.IsUp ? "UP" : "DOWN")}({a.Detail})"));
        await _eventRepository.AppendAsync(eventType, severity, transition.Reason, detailText, checkTimestamp, cancellationToken);

        var ackLinksBlock = BuildAckLinksBlock(opts, _cloudOptions.CurrentValue);

        if (transition.ShouldTriggerOutageAlert)
        {
            var localNow = _clock.LocalNow;
            var body = $"""
                ALERTA: CORTE DE LUZ DETECTADO

                Fecha/Hora local : {localNow:yyyy-MM-dd HH:mm:ss zzz}
                Equipo monitor   : {Environment.MachineName}
                Gateway local    : {gatewayIp ?? "N/D"} (UP)
                Canarios caídos  : {downCount} consecutivos de la cola (tope K={thresholdK})
                Plan de energía  : {powerAction?.Detail ?? "Sin cambios"}
                {ackLinksBlock}
                Detalle de la cascada:
                {string.Join(Environment.NewLine, attempts.Select(a => $"  #{a.QueuePosition} {a.IpAddress} ({a.Hostname ?? "sin nombre"}) -> {(a.IsUp ? "UP" : "DOWN")} [{a.Detail}]"))}

                El servicio seguirá monitoreando cada {opts.OutageCheckIntervalSeconds}s y reenviará alertas (Push c/{opts.OutagePushReminderMinutes}m, Email c/{opts.OutageEmailReminderMinutes}m) hasta que confirmes "Entendido" o vuelva la luz.
                """;

            await _notifications.DispatchAsync(
                new NotificationMessage(NotificationKind.OutageDetected, "[ALERTA] Corte de luz detectado - Detector IoT", body, checkTimestamp),
                cancellationToken);
            _cloudHeartbeat?.TriggerImmediateSync();
        }
        else if (transition.ShouldTriggerRecoveryAlert)
        {
            var localNow = _clock.LocalNow;
            var durationText = persisted.OutageStartedUtc.HasValue
                ? FormatDuration(checkTimestamp - persisted.OutageStartedUtc.Value)
                : "N/D";

            var body = $"""
                RECUPERACIÓN: VOLVIÓ LA LUZ

                Fecha/Hora local : {localNow:yyyy-MM-dd HH:mm:ss zzz}
                Equipo monitor   : {Environment.MachineName}
                Duración aprox.  : {durationText}
                Canarios activos : {upCount} respondieron UP
                Plan de energía  : {powerAction?.Detail ?? "Sin cambios"}

                Detalle:
                {string.Join(Environment.NewLine, attempts.Select(a => $"  #{a.QueuePosition} {a.IpAddress} ({a.Hostname ?? "sin nombre"}) -> {(a.IsUp ? "UP" : "DOWN")} [{a.Detail}]"))}
                """;

            await _notifications.DispatchAsync(
                new NotificationMessage(NotificationKind.PowerRecovered, "[OK] Volvió la luz - Detector IoT", body, checkTimestamp),
                cancellationToken);
            _cloudHeartbeat?.TriggerImmediateSync();
        }
        else if (sendPushReminder || sendEmailReminder)
        {
            var elapsedText = FormatDuration(checkTimestamp - (outageStartedUtc ?? checkTimestamp));
            var localNow = _clock.LocalNow;

            if (sendPushReminder)
            {
                var pushBody = $"""
                    CORTE EN CURSO ({elapsedText}) - Aviso #{pushAlertCount}
                    Tocá "Entendido" para silenciar las alertas hasta que vuelva la luz.
                    Canarios caídos: {downCount} | Estado: {transition.NextState}
                    """;

                await _notifications.DispatchAsync(
                    new NotificationMessage(
                        NotificationKind.OutageReminder,
                        $"[ALERTA #{pushAlertCount}] Corte de luz ({elapsedText})",
                        pushBody,
                        checkTimestamp,
                        TargetChannel: "WebPush",
                        AlertSequence: pushAlertCount),
                    cancellationToken);
            }

            if (sendEmailReminder)
            {
                var emailBody = $"""
                    RECORDATORIO #{emailAlertCount}: CORTE DE LUZ SIGUE ACTIVO

                    Fecha/Hora local : {localNow:yyyy-MM-dd HH:mm:ss zzz}
                    Tiempo transcurr.: {elapsedText}
                    Equipo monitor   : {Environment.MachineName}
                    Estado actual    : {transition.NextState} ({downCount} caídos / {upCount} UP)
                    {ackLinksBlock}
                    Recibirás recordatorios por Push cada {opts.OutagePushReminderMinutes}m y por Email cada {opts.OutageEmailReminderMinutes}m hasta que confirmes "Entendido" o vuelva la luz.
                    """;

                await _notifications.DispatchAsync(
                    new NotificationMessage(
                        NotificationKind.OutageReminder,
                        $"[ALERTA #{emailAlertCount}] Corte de luz continúa ({elapsedText}) - Detector IoT",
                        emailBody,
                        checkTimestamp,
                        TargetChannel: "SMTP",
                        AlertSequence: emailAlertCount),
                    cancellationToken);
            }
        }

        return new CascadeCheckOutcome(
            checkTimestamp,
            previousState,
            transition.NextState,
            gatewayUp,
            gatewayIp,
            queue.Count,
            thresholdK,
            attempts.Count,
            upCount,
            downCount,
            transition.StateChanged,
            transition.Reason,
            attempts);
    }

    private static string BuildAckLinksBlock(MonitorOptions opts, CloudHeartbeatOptions cloudOpts)
    {
        var lines = new List<string>();
        var homeUrl = opts.PublicBaseUrl?.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(homeUrl))
            lines.Add($"Silenciar (App Casa) : {homeUrl}/mobile.html?ack=1");
        var cloudUrl = cloudOpts.BaseUrl?.Trim().TrimEnd('/');
        if (cloudOpts.Enabled && !string.IsNullOrWhiteSpace(cloudUrl))
            lines.Add($"Silenciar (Cloud)    : {cloudUrl}/iot?ack=1");
        return lines.Count == 0 ? string.Empty : Environment.NewLine + string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private sealed class StaticFallbackOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
            return $"{(int)duration.TotalHours}h {duration.Minutes}m {duration.Seconds}s";
        if (duration.TotalMinutes >= 1)
            return $"{duration.Minutes}m {duration.Seconds}s";
        return $"{duration.Seconds}s";
    }
}
