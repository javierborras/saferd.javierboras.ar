using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class OutageMonitorCoordinator : IOutageMonitorCoordinator
{
    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private readonly IDiscoveryService _discoveryService;
    private readonly ICascadeCheckService _cascadeCheckService;
    private readonly IDailyHealthReportService _dailyReportService;
    private readonly IDeviceRepository _deviceRepository;
    private readonly IStateRepository _stateRepository;
    private readonly IEventRepository _eventRepository;
    private readonly ICanaryQueueSelector _queueSelector;
    private readonly INotificationDispatcher _notifications;
    private readonly IPowerPolicyManager _powerPolicy;
    private readonly ICloudHeartbeatService? _cloudHeartbeat;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<MonitorOptions> _options;

    private volatile bool _isScanning;
    private volatile bool _isChecking;
    private string? _lastGatewayIp;
    private bool? _lastGatewayUp;

    public OutageMonitorCoordinator(
        IDiscoveryService discoveryService,
        ICascadeCheckService cascadeCheckService,
        IDailyHealthReportService dailyReportService,
        IDeviceRepository deviceRepository,
        IStateRepository stateRepository,
        IEventRepository eventRepository,
        ICanaryQueueSelector queueSelector,
        INotificationDispatcher notifications,
        IPowerPolicyManager powerPolicy,
        ISystemClock clock,
        IOptionsMonitor<MonitorOptions> options,
        ICloudHeartbeatService? cloudHeartbeat = null)
    {
        _discoveryService = discoveryService;
        _cascadeCheckService = cascadeCheckService;
        _dailyReportService = dailyReportService;
        _deviceRepository = deviceRepository;
        _stateRepository = stateRepository;
        _eventRepository = eventRepository;
        _queueSelector = queueSelector;
        _notifications = notifications;
        _powerPolicy = powerPolicy;
        _clock = clock;
        _options = options;
        _cloudHeartbeat = cloudHeartbeat;
    }

    public async Task<HealthSnapshot> GetHealthSnapshotAsync(CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        var now = _clock.UtcNow;
        var state = await _stateRepository.GetAsync(cancellationToken);
        var devices = await _deviceRepository.GetAllAsync(cancellationToken);
        var queue = _queueSelector.BuildPriorityQueue(devices);
        var excluded = devices
            .Where(d => d.Status == CanaryStatus.Excluded)
            .OrderBy(d => d.IpAddress, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var recentEvents = await _eventRepository.GetRecentAsync(50, cancellationToken);

        var thresholdK = _queueSelector.ComputeEffectiveThreshold(queue.Count);
        var isHealthy = state.State == MonitorState.Online && queue.Count >= Math.Max(1, opts.MinimumCanariesForOutage);

        var healthLabel = state.State switch
        {
            MonitorState.Online when queue.Count >= Math.Max(1, opts.MinimumCanariesForOutage) => "Saludable (Energía OK)",
            MonitorState.Online => "Advertencia (Pocos canarios activos)",
            MonitorState.Suspect => "Sospecha de corte (Verificando)",
            MonitorState.Outage => "CORTE DE LUZ ACTIVO",
            MonitorState.Recovering => "Recuperando energía",
            MonitorState.NetworkDown => "Sin acceso al Gateway local",
            _ => state.State.ToString()
        };

        DateTimeOffset? nextScanUtc = state.LastScanUtc?.AddHours(Math.Max(1, opts.ScanIntervalHours));
        DateTimeOffset? nextCheckUtc = state.LastCheckUtc is null
            ? null
            : state.State is MonitorState.Outage or MonitorState.Recovering
                ? state.LastCheckUtc.Value.AddSeconds(Math.Max(15, opts.OutageCheckIntervalSeconds))
                : state.LastCheckUtc.Value.AddMinutes(Math.Max(1, opts.CheckIntervalMinutes));

        double? outageSeconds = state.OutageStartedUtc.HasValue
            ? Math.Max(0, Math.Round((now - state.OutageStartedUtc.Value).TotalSeconds))
            : null;

        var (schemeGuid, schemeName) = await _powerPolicy.GetActiveSchemeAsync(cancellationToken);
        var activePowerScheme = schemeName ?? schemeGuid ?? "Desconocido";

        return new HealthSnapshot(
            state.State,
            healthLabel,
            isHealthy,
            _isScanning,
            _isChecking,
            _lastGatewayIp ?? opts.GatewayIp,
            _lastGatewayUp,
            activePowerScheme,
            devices.Count,
            queue.Count,
            excluded.Count,
            thresholdK,
            state.OutageStartedUtc,
            outageSeconds,
            state.LastScanUtc,
            nextScanUtc,
            state.LastCheckUtc,
            nextCheckUtc,
            state.LastDailyReportUtc,
            state.LastCheckSummary,
            queue,
            excluded,
            recentEvents,
            state.OutageAcknowledgedUtc.HasValue,
            state.OutageAcknowledgedUtc,
            state.OutageAcknowledgedBy,
            state.PushAlertCount,
            state.EmailAlertCount,
            _cloudHeartbeat?.LastAttemptOk,
            _cloudHeartbeat?.LastSuccessUtc);
    }

    public async Task<ScanSummary> TriggerScanAsync(bool force, CancellationToken cancellationToken)
    {
        await _operationLock.WaitAsync(cancellationToken);
        try
        {
            _isScanning = true;
            return await _discoveryService.RunDiscoveryAsync(force, cancellationToken);
        }
        finally
        {
            _isScanning = false;
            _operationLock.Release();
        }
    }

    public async Task<CascadeCheckOutcome> TriggerCheckAsync(CancellationToken cancellationToken)
    {
        await _operationLock.WaitAsync(cancellationToken);
        try
        {
            _isChecking = true;
            var outcome = await _cascadeCheckService.RunCascadeCheckAsync(cancellationToken);
            _lastGatewayIp = outcome.GatewayIp;
            _lastGatewayUp = outcome.GatewayUp;
            return outcome;
        }
        finally
        {
            _isChecking = false;
            _operationLock.Release();
        }
    }

    public async Task<bool> SetDeviceStatusAsync(string deviceId, CanaryStatus status, string? reason, CancellationToken cancellationToken)
    {
        var existing = await _deviceRepository.GetByIdAsync(deviceId, cancellationToken);
        if (existing is null)
            return false;

        await _deviceRepository.UpdateStatusAsync(deviceId, status, status == CanaryStatus.Excluded ? (reason ?? "Excluido manualmente") : null, cancellationToken);
        await _eventRepository.AppendAsync(
            "DEVICE_STATUS_CHANGED",
            "Info",
            $"Dispositivo {existing.IpAddress} ({existing.Hostname ?? existing.Id}) cambiado a {status}.",
            reason,
            _clock.UtcNow,
            cancellationToken);
        return true;
    }

    public async Task<bool> AcknowledgeOutageAsync(string source, bool notifyCloud, CancellationToken cancellationToken)
    {
        var state = await _stateRepository.GetAsync(cancellationToken);
        var hasActiveOutage = state.State is MonitorState.Outage or MonitorState.Recovering || state.OutageStartedUtc.HasValue;
        if (!hasActiveOutage)
        {
            return false;
        }

        if (state.OutageAcknowledgedUtc.HasValue)
        {
            if (notifyCloud)
                _cloudHeartbeat?.TriggerImmediateSync();
            return true;
        }

        var now = _clock.UtcNow;
        var cleanSource = string.IsNullOrWhiteSpace(source) ? "App Móvil" : source.Trim();
        var updated = state with
        {
            OutageAcknowledgedUtc = now,
            OutageAcknowledgedBy = cleanSource
        };

        await _stateRepository.SaveAsync(state, updated, cancellationToken);
        await _eventRepository.AppendAsync(
            "OUTAGE_ACKNOWLEDGED",
            "Info",
            $"Corte confirmado por {cleanSource}. Alertas repetitivas silenciadas hasta recuperación.",
            null,
            now,
            cancellationToken);

        if (notifyCloud)
        {
            _cloudHeartbeat?.TriggerImmediateSync();
        }

        return true;
    }

    public async Task SendTestNotificationAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var localNow = _clock.LocalNow;
        var msg = new NotificationMessage(
            NotificationKind.Test,
            "[Prueba] Detector IoT - Verificación SMTP",
            $"Correo de prueba enviado correctamente desde Detector IoT ({Environment.MachineName}) el {localNow:yyyy-MM-dd HH:mm:ss zzz}.",
            now);

        await _notifications.DispatchAsync(msg, cancellationToken);
    }

    public async Task SendTestPushAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var localNow = _clock.LocalNow;
        var msg = new NotificationMessage(
            NotificationKind.Test,
            "[Prueba Push] Detector IoT ⚡",
            $"Push de alta prioridad recibido ({localNow:HH:mm:ss}). ¡Tu celular está listo para alertas!",
            now,
            TargetChannel: "WebPush");

        await _notifications.DispatchAsync(msg, cancellationToken);
    }

    public async Task SendDailyReportNowAsync(CancellationToken cancellationToken)
    {
        await _dailyReportService.SendDailyReportIfDueAsync(force: true, cancellationToken);
    }
}
