using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class DailyHealthReportService : IDailyHealthReportService
{
    private readonly IDeviceRepository _deviceRepository;
    private readonly IStateRepository _stateRepository;
    private readonly IEventRepository _eventRepository;
    private readonly ICanaryQueueSelector _queueSelector;
    private readonly INotificationDispatcher _notifications;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ILogger<DailyHealthReportService> _logger;

    public DailyHealthReportService(
        IDeviceRepository deviceRepository,
        IStateRepository stateRepository,
        IEventRepository eventRepository,
        ICanaryQueueSelector queueSelector,
        INotificationDispatcher notifications,
        ISystemClock clock,
        IOptionsMonitor<MonitorOptions> options,
        ILogger<DailyHealthReportService> logger)
    {
        _deviceRepository = deviceRepository;
        _stateRepository = stateRepository;
        _eventRepository = eventRepository;
        _queueSelector = queueSelector;
        _notifications = notifications;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async Task<bool> SendDailyReportIfDueAsync(bool force, CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        var localNow = _clock.LocalNow;
        var utcNow = _clock.UtcNow;
        var state = await _stateRepository.GetAsync(cancellationToken);

        if (!force)
        {
            var scheduledToday = new DateTimeOffset(
                localNow.Year, localNow.Month, localNow.Day,
                Math.Clamp(opts.DailyReportHour, 0, 23),
                Math.Clamp(opts.DailyReportMinute, 0, 59),
                0,
                localNow.Offset);

            if (localNow < scheduledToday)
            {
                return false;
            }

            if (state.LastDailyReportUtc.HasValue &&
                state.LastDailyReportUtc.Value.ToLocalTime().Date == localNow.Date)
            {
                return false;
            }
        }

        var devices = await _deviceRepository.GetAllAsync(cancellationToken);
        var queue = _queueSelector.BuildPriorityQueue(devices);
        var excludedCount = devices.Count(d => d.Status == CanaryStatus.Excluded);
        var thresholdK = _queueSelector.ComputeEffectiveThreshold(queue.Count);

        var last24hEvents = await _eventRepository.GetSinceAsync(utcNow.AddHours(-24), cancellationToken);
        var outages24h = last24hEvents.Count(e => e.EventType == "OUTAGE_DETECTED");

        var topCanaries = queue.Take(5).Select((d, idx) =>
            $"  #{idx + 1} {d.IpAddress} ({d.Hostname ?? d.MacAddress ?? "sin nombre"}) | Score: {d.ReliabilityScore:F0}% | Uptime: {d.UptimePercent:F1}% | Último: {(d.LastProbeUp ? "UP" : "DOWN")}");

        var statusLabel = state.State == MonitorState.Online ? "SALUDABLE (ONLINE)" : $"ATENCIÓN ({state.State})";

        var body = $"""
            REPORTE DIARIO DE SALUD - DETECTOR IOT

            Fecha/Hora local  : {localNow:yyyy-MM-dd HH:mm:ss zzz}
            Equipo monitor    : {Environment.MachineName}
            Estado general    : {statusLabel}
            Último chequeo    : {state.LastCheckUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "Sin chequeos"}
            Último escaneo    : {state.LastScanUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "Sin escaneos"}
            Resumen           : {state.LastCheckSummary ?? "Operación normal"}

            Inventario de Canarios:
              - Activos en cola  : {queue.Count} (tope de confianza K = {thresholdK})
              - Excluidos        : {excludedCount}
              - Cortes últ. 24h  : {outages24h}

            Top 5 en la cola de prioridad:
            {(queue.Count > 0 ? string.Join(Environment.NewLine, topCanaries) : "  (Sin canarios activos)")}

            Dashboard local: {opts.ListenUrl}
            """;

        await _notifications.DispatchAsync(
            new NotificationMessage(
                NotificationKind.DailyHealthReport,
                $"[Reporte Diario] Detector IoT - {statusLabel}",
                body,
                utcNow),
            cancellationToken);

        await _stateRepository.SaveAsync(state, state with { LastDailyReportUtc = utcNow }, cancellationToken);
        await _eventRepository.AppendAsync("DAILY_REPORT", "Info", $"Reporte diario enviado ({statusLabel}).", null, utcNow, cancellationToken);
        _logger.LogInformation("Reporte diario de salud enviado.");
        return true;
    }
}
