using System.Net.Http.Json;
using System.Text.Json;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using DetectorIot.Service.Infrastructure.Network;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Notifications;

public sealed class CloudHeartbeatService : ICloudHeartbeatService
{
    private readonly IStateRepository _stateRepository;
    private readonly IEventRepository _eventRepository;
    private readonly IDeviceRepository _deviceRepository;
    private readonly ICanaryQueueSelector _queueSelector;
    private readonly IVapidKeyProvider _vapidKeyProvider;
    private readonly IApiTokenProvider _apiTokenProvider;
    private readonly IPushSubscriptionRepository _pushSubscriptionRepository;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<MonitorOptions> _monitorOptions;
    private readonly IOptionsMonitor<CloudHeartbeatOptions> _cloudOptions;
    private readonly ILogger<CloudHeartbeatService> _logger;
    private readonly SemaphoreSlim _signal = new(0, 1);

    private volatile bool _hasAttempted;
    private volatile bool _lastAttemptOk;
    private DateTimeOffset? _lastSuccessUtc;
    private volatile string? _lastError;

    private readonly Func<HttpClient> _createClient;

    public CloudHeartbeatService(
        Func<HttpClient> createClient,
        IStateRepository stateRepository,
        IEventRepository eventRepository,
        IDeviceRepository deviceRepository,
        ICanaryQueueSelector queueSelector,
        IVapidKeyProvider vapidKeyProvider,
        IApiTokenProvider apiTokenProvider,
        IPushSubscriptionRepository pushSubscriptionRepository,
        ISystemClock clock,
        IOptionsMonitor<MonitorOptions> monitorOptions,
        IOptionsMonitor<CloudHeartbeatOptions> cloudOptions,
        ILogger<CloudHeartbeatService> logger)
    {
        _stateRepository = stateRepository;
        _eventRepository = eventRepository;
        _deviceRepository = deviceRepository;
        _queueSelector = queueSelector;
        _vapidKeyProvider = vapidKeyProvider;
        _apiTokenProvider = apiTokenProvider;
        _pushSubscriptionRepository = pushSubscriptionRepository;
        _clock = clock;
        _monitorOptions = monitorOptions;
        _cloudOptions = cloudOptions;
        _logger = logger;
        _createClient = createClient;
    }

    public bool? LastAttemptOk => _hasAttempted ? _lastAttemptOk : null;
    public DateTimeOffset? LastSuccessUtc => _lastSuccessUtc;
    public string? LastError => _lastError;

    public void TriggerImmediateSync()
    {
        try
        {
            if (_signal.CurrentCount == 0)
            {
                _signal.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // Already signaled
        }
    }

    public async Task WaitForNextTickOrSignalAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        await _signal.WaitAsync(delay, cancellationToken);
    }

    public async Task<bool> SendHeartbeatAsync(CancellationToken cancellationToken)
    {
        var opts = _cloudOptions.CurrentValue;
        var baseUrl = opts.BaseUrl?.Trim().TrimEnd('/');
        if (!opts.Enabled || string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(opts.SharedSecret))
        {
            return false;
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var destination) ||
            destination.Scheme != Uri.UriSchemeHttps || destination.UserInfo.Length != 0)
        {
            _logger.LogWarning("El destino de heartbeat requiere HTTPS");
            return false;
        }

        _hasAttempted = true;
        try
        {
            var monOpts = _monitorOptions.CurrentValue;
            var state = await _stateRepository.GetAsync(cancellationToken);
            var devices = await _deviceRepository.GetAllAsync(cancellationToken);
            var queue = _queueSelector.BuildPriorityQueue(devices);
            var vapid = await _vapidKeyProvider.GetOrCreateKeysAsync(cancellationToken);
            var apiToken = await _apiTokenProvider.GetOrCreateTokenAsync(cancellationToken);
            var subs = await _pushSubscriptionRepository.GetAllAsync(cancellationToken);

            var now = _clock.UtcNow;
            var wolTarget = LocalWolTargetResolver.ResolvePrimaryTarget();
            var payload = new
            {
                machineName = Environment.MachineName,
                timestampUtc = now,
                state = state.State.ToString(),
                healthLabel = state.State switch
                {
                    MonitorState.Online => "Saludable (Energía OK)",
                    MonitorState.Suspect => "Sospecha de corte",
                    MonitorState.Outage => "CORTE DE LUZ ACTIVO",
                    MonitorState.Recovering => "Recuperando energía",
                    MonitorState.NetworkDown => "Sin acceso al Gateway local",
                    _ => state.State.ToString()
                },
                gatewayUp = state.State != MonitorState.NetworkDown,
                activeCanaries = queue.Count,
                outageStartedUtc = state.OutageStartedUtc,
                isOutageAcknowledged = state.OutageAcknowledgedUtc.HasValue,
                outageAcknowledgedUtc = state.OutageAcknowledgedUtc,
                outageAcknowledgedBy = state.OutageAcknowledgedBy,
                lastRecoveryUtc = state.LastRecoveryUtc,
                lastPushAlertUtc = state.LastPushAlertUtc,
                lastEmailAlertUtc = state.LastEmailAlertUtc,
                publicBaseUrl = monOpts.PublicBaseUrl?.Trim().TrimEnd('/'),
                apiToken,
                vapid = new
                {
                    publicKey = vapid.PublicKey,
                    privateKey = vapid.PrivateKey,
                    subject = vapid.Subject
                },
                pushSubscriptions = subs.Select(s => new
                {
                    endpoint = s.Endpoint,
                    p256dh = s.P256dh,
                    auth = s.Auth,
                    deviceLabel = s.DeviceLabel
                }).ToList(),
                wolTarget = wolTarget is null
                    ? null
                    : new
                    {
                        macAddress = wolTarget.MacAddress,
                        broadcastAddress = wolTarget.BroadcastAddress,
                        port = wolTarget.Port
                    }
            };

            var timeoutSec = Math.Clamp(opts.TimeoutSeconds, 3, 60);
            using var http = _createClient();
            http.Timeout = TimeSpan.FromSeconds(timeoutSec);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/iot/heartbeat")
            {
                Content = JsonContent.Create(payload)
            };
            request.Headers.TryAddWithoutValidation("X-Heartbeat-Key", opts.SharedSecret.Trim());

            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errText = $"HTTP {(int)response.StatusCode}";
                _lastAttemptOk = false;
                _lastError = errText;
                _logger.LogWarning("Cloud heartbeat falló: {Error}", errText);
                return false;
            }

            _lastAttemptOk = true;
            _lastSuccessUtc = now;
            _lastError = null;

            var body = await response.Content.ReadFromJsonAsync<HeartbeatResponse>(cancellationToken: cancellationToken);
            if (body?.AckRequested == true)
            {
                await ApplyCloudAckAsync(body.AckBy, cancellationToken);
            }

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _lastAttemptOk = false;
            _lastError = ex.Message;
            _logger.LogWarning(ex, "Error enviando heartbeat al cloud watchdog ({Url}).", baseUrl);
            return false;
        }
    }

    private async Task ApplyCloudAckAsync(string? ackBy, CancellationToken cancellationToken)
    {
        var state = await _stateRepository.GetAsync(cancellationToken);
        var hasActiveOutage = state.State is MonitorState.Outage or MonitorState.Recovering || state.OutageStartedUtc.HasValue;
        if (!hasActiveOutage || state.OutageAcknowledgedUtc.HasValue)
        {
            return;
        }

        var now = _clock.UtcNow;
        var source = string.IsNullOrWhiteSpace(ackBy) ? "Cloud MonsterASP" : ackBy.Trim();
        var updated = state with
        {
            OutageAcknowledgedUtc = now,
            OutageAcknowledgedBy = source
        };

        await _stateRepository.SaveAsync(state, updated, cancellationToken);
        await _eventRepository.AppendAsync(
            "OUTAGE_ACKNOWLEDGED",
            "Info",
            $"Corte confirmado remotamente desde {source}. Alertas repetitivas silenciadas.",
            null,
            now,
            cancellationToken);

        _logger.LogInformation("ACK remoto sincronizado desde Cloud Watchdog ({Source}).", source);
    }

    private sealed record HeartbeatResponse(bool Ok, bool AckRequested, DateTimeOffset? AckTimestampUtc, string? AckBy);
}
