using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DetectorIot.CloudWatchdog.Configuration;
using DetectorIot.CloudWatchdog.Models;
using DetectorIot.CloudWatchdog.Services;
using Microsoft.Extensions.Options;

namespace DetectorIot.CloudWatchdog;

public static class HostedCloudWatchdog
{
    public static void Register(WebApplicationBuilder builder)
    {
        builder.Services.Configure<WatchdogOptions>(builder.Configuration.GetSection(WatchdogOptions.SectionName));
        builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));

        builder.Services.AddSingleton<WatchdogStateStore>();
        builder.Services.AddSingleton<CloudAlertSender>();
        builder.Services.AddSingleton<WatchdogEvaluator>();
        builder.Services.AddHostedService<WatchdogBackgroundService>();
    }

    public static void Map(WebApplication app)
    {
        var dashboardHtml = LoadDashboardHtml();

        app.MapGet("/iot", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return Results.Content(dashboardHtml, "text/html; charset=utf-8");
        });

        app.MapGet("/iot.html", (HttpContext httpContext) =>
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            return Results.Content(dashboardHtml, "text/html; charset=utf-8");
        });

        app.MapPost("/api/iot/heartbeat", async (
            HttpRequest httpReq,
            HeartbeatRequest req,
            IOptionsMonitor<WatchdogOptions> optsMonitor,
            WatchdogStateStore store,
            WatchdogEvaluator evaluator,
            CancellationToken ct) =>
        {
            var opts = optsMonitor.CurrentValue;
            var key = httpReq.Headers["X-Heartbeat-Key"].ToString();
            if (!FixedEquals(opts.SharedSecret, key))
            {
                return Results.Unauthorized();
            }

            var now = DateTimeOffset.UtcNow;
            var wasLostInfo = await store.MutateAsync(state =>
            {
                var wasLost = state.IsConnectionLost;
                var lostSince = state.ConnectionLostStartedUtc ?? state.LastHeartbeatUtc ?? now;
                var prevRecovery = state.HomeLastRecoveryUtc;

                state.HasReceivedHeartbeat = true;
                state.LastHeartbeatUtc = now;
                state.MachineName = string.IsNullOrWhiteSpace(req.MachineName) ? state.MachineName : req.MachineName.Trim();
                state.HomeState = req.State ?? "Unknown";
                state.HomeHealthLabel = req.HealthLabel ?? state.HomeState;
                state.HomeGatewayUp = req.GatewayUp;
                state.HomeActiveCanaries = req.ActiveCanaries;
                state.HomeOutageStartedUtc = req.OutageStartedUtc;
                state.HomeOutageAcknowledged = req.IsOutageAcknowledged;
                state.HomeOutageAcknowledgedUtc = req.OutageAcknowledgedUtc;
                state.HomeOutageAcknowledgedBy = req.OutageAcknowledgedBy;
                state.HomeLastRecoveryUtc = req.LastRecoveryUtc;

                if (!string.IsNullOrWhiteSpace(req.PublicBaseUrl))
                    state.HomePublicBaseUrl = req.PublicBaseUrl.Trim().TrimEnd('/');
                if (!string.IsNullOrWhiteSpace(req.ApiToken))
                    state.SyncedApiToken = req.ApiToken.Trim();
                if (req.Vapid is not null && !string.IsNullOrWhiteSpace(req.Vapid.PublicKey) && !string.IsNullOrWhiteSpace(req.Vapid.PrivateKey))
                    state.Vapid = req.Vapid;
                if (req.PushSubscriptions is not null)
                    state.PushSubscriptions = req.PushSubscriptions;
                if (req.WolTarget is not null)
                {
                    var normalizedMac = NormalizeMac(req.WolTarget.MacAddress);
                    if (normalizedMac is not null)
                    {
                        var broadcast = string.IsNullOrWhiteSpace(req.WolTarget.BroadcastAddress)
                            ? "255.255.255.255"
                            : req.WolTarget.BroadcastAddress.Trim();
                        var port = Math.Clamp(req.WolTarget.Port <= 0 ? 9 : req.WolTarget.Port, 1, 65535);
                        state.WolTarget = new WolTargetDto(normalizedMac, broadcast, port);
                    }
                }

                var isHomeOnline = string.Equals(state.HomeState, "Online", StringComparison.OrdinalIgnoreCase);

                if (wasLost)
                {
                    state.IsConnectionLost = false;
                    state.ConnectionLostStartedUtc = null;
                    state.QuietInfoPushSentForCurrentLoss = false;
                    state.AddEvent("CONNECTION_RESTORED", "Info", $"Latido de {state.MachineName ?? "casa"} restaurado tras {WatchdogEvaluator.FormatDuration(now - lostSince)}.", now);

                    if (state.PendingWake is not null)
                    {
                        state.PendingWake = null;
                        state.AddEvent("WOL_HOST_ONLINE", "Info", $"{state.MachineName ?? "JAVIDESK"} volvió a responder luego de la solicitud Wake-on-LAN.", now);
                    }
                }

                if (isHomeOnline)
                {
                    // Clear Cloud alert counters and ACK once home confirms normal Online state
                    state.CloudAckUtc = null;
                    state.CloudAckBy = null;
                    state.PendingAckForHome = false;
                    state.CloudPushAlertCount = 0;
                    state.CloudEmailAlertCount = 0;
                    state.LastCloudPushAlertUtc = null;
                    state.LastCloudEmailAlertUtc = null;
                }
                else if (req.IsOutageAcknowledged)
                {
                    state.PendingAckForHome = false;
                }

                var ackRequested = state.PendingAckForHome && !isHomeOnline && !req.IsOutageAcknowledged;
                var homeJustRecovered = req.LastRecoveryUtc.HasValue && req.LastRecoveryUtc != prevRecovery && (now - req.LastRecoveryUtc.Value) < TimeSpan.FromMinutes(10);

                return new
                {
                    WasLost = wasLost,
                    Downtime = now - lostSince,
                    HomeJustRecovered = homeJustRecovered,
                    MachineName = state.MachineName ?? "Casa",
                    Vapid = state.Vapid,
                    Subs = state.PushSubscriptions.ToList(),
                    Response = new HeartbeatResponse(true, ackRequested, state.CloudAckUtc, state.CloudAckBy)
                };
            }, ct);

            if (wasLostInfo.WasLost)
            {
                await evaluator.NotifyConnectionRestoredAsync(
                    wasLostInfo.MachineName,
                    wasLostInfo.Downtime,
                    wasLostInfo.HomeJustRecovered,
                    wasLostInfo.Vapid,
                    wasLostInfo.Subs,
                    ct);
            }

            return Results.Ok(wasLostInfo.Response);
        });

        app.MapGet("/api/iot/watchdog", async (WatchdogEvaluator evaluator, WatchdogStateStore store, CancellationToken ct) =>
        {
            await evaluator.EvaluateAsync(ct);
            var snapshot = await store.ReadAsync(s => new
            {
                alive = true,
                serverTimeUtc = DateTimeOffset.UtcNow,
                hasReceivedHeartbeat = s.HasReceivedHeartbeat,
                isConnectionLost = s.IsConnectionLost,
                homeState = s.HomeState,
                secondsSinceHeartbeat = s.LastHeartbeatUtc.HasValue
                    ? Math.Max(0, (int)(DateTimeOffset.UtcNow - s.LastHeartbeatUtc.Value).TotalSeconds)
                    : (int?)null,
                subscriptionCount = s.PushSubscriptions.Count
            }, ct);

            return Results.Ok(snapshot);
        });

        app.MapGet("/api/iot/status", async (
            HttpRequest httpReq,
            IOptionsMonitor<WatchdogOptions> optsMonitor,
            WatchdogStateStore store,
            CancellationToken ct) =>
        {
            if (!await IsAuthorizedForUserApiAsync(httpReq, optsMonitor.CurrentValue, store, ct))
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var data = await store.ReadAsync(s => new
            {
                serverTimeUtc = now,
                hasReceivedHeartbeat = s.HasReceivedHeartbeat,
                lastHeartbeatUtc = s.LastHeartbeatUtc,
                secondsSinceHeartbeat = s.LastHeartbeatUtc.HasValue
                    ? Math.Max(0, (int)(now - s.LastHeartbeatUtc.Value).TotalSeconds)
                    : (int?)null,
                machineName = s.MachineName,
                homeState = s.HomeState,
                homeHealthLabel = s.HomeHealthLabel,
                homeGatewayUp = s.HomeGatewayUp,
                homeActiveCanaries = s.HomeActiveCanaries,
                homeOutageStartedUtc = s.HomeOutageStartedUtc,
                homePublicBaseUrl = s.HomePublicBaseUrl,
                isConnectionLost = s.IsConnectionLost,
                connectionLostStartedUtc = s.ConnectionLostStartedUtc,
                isEffectiveAcknowledged = s.IsEffectiveAcknowledged,
                acknowledgedBy = s.HomeOutageAcknowledged ? s.HomeOutageAcknowledgedBy : s.CloudAckBy,
                acknowledgedUtc = s.HomeOutageAcknowledged ? s.HomeOutageAcknowledgedUtc : s.CloudAckUtc,
                pendingAckForHome = s.PendingAckForHome,
                cloudPushAlertCount = s.CloudPushAlertCount,
                cloudEmailAlertCount = s.CloudEmailAlertCount,
                subscriptionCount = s.PushSubscriptions.Count,
                wol = BuildWolSnapshot(s, now),
                events = s.Events.Take(30).ToList()
            }, ct);

            return Results.Ok(data);
        });

        app.MapPost("/api/iot/ack", async (
            HttpRequest httpReq,
            AckRequest? req,
            IOptionsMonitor<WatchdogOptions> optsMonitor,
            WatchdogStateStore store,
            CancellationToken ct) =>
        {
            if (!await IsAuthorizedForUserApiAsync(httpReq, optsMonitor.CurrentValue, store, ct))
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var source = string.IsNullOrWhiteSpace(req?.Source) ? "Cloud MonsterASP" : req!.Source!.Trim();

            await store.MutateAsync(state =>
            {
                state.CloudAckUtc = now;
                state.CloudAckBy = source;
                state.PendingAckForHome = true;
                state.AddEvent("CLOUD_ACKNOWLEDGED", "Info", $"Corte/alerta confirmada por {source}. Alertas silenciadas y pendientes de sincronizar con casa.", now);
                return 0;
            }, ct);

            return Results.Ok(new { acknowledged = true, timestampUtc = now });
        });

        app.MapPost("/api/iot/wake", async (
            HttpRequest httpReq,
            WakeRequestDto? req,
            IOptionsMonitor<WatchdogOptions> optsMonitor,
            WatchdogStateStore store,
            CancellationToken ct) =>
        {
            if (!await IsAuthorizedForUserApiAsync(httpReq, optsMonitor.CurrentValue, store, ct))
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var source = string.IsNullOrWhiteSpace(req?.Source) ? "Cliente Remoto" : req!.Source!.Trim();

            var outcome = await store.MutateAsync<(bool Ok, string? Error, PendingWakeCommand? Command, object? Wol)>(state =>
            {
                var rawMac = !string.IsNullOrWhiteSpace(req?.MacAddress)
                    ? req!.MacAddress
                    : state.WolTarget?.MacAddress;
                var mac = NormalizeMac(rawMac);
                if (mac is null)
                {
                    return (false, "No hay una dirección MAC válida configurada para Wake-on-LAN.", null, null);
                }

                var broadcast = !string.IsNullOrWhiteSpace(req?.BroadcastAddress)
                    ? req!.BroadcastAddress!.Trim()
                    : !string.IsNullOrWhiteSpace(state.WolTarget?.BroadcastAddress)
                        ? state.WolTarget!.BroadcastAddress
                        : "255.255.255.255";
                var port = Math.Clamp(req?.Port ?? state.WolTarget?.Port ?? 9, 1, 65535);

                if (state.WolTarget is null)
                {
                    state.WolTarget = new WolTargetDto(mac, broadcast, port);
                }

                var requestId = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
                var command = new PendingWakeCommand(
                    RequestId: requestId,
                    RequestedUtc: now,
                    ExpiresUtc: now.AddMinutes(3),
                    RequestedBy: source,
                    MacAddress: mac,
                    BroadcastAddress: broadcast,
                    Port: port);

                state.PendingWake = command;
                state.AddEvent(
                    "WOL_REQUESTED",
                    "Info",
                    $"Solicitud de encendido remoto enviada por {source} ({mac} → {broadcast}:{port}).",
                    now);

                return (true, null, command, BuildWolSnapshot(state, now));
            }, ct);

            if (!outcome.Ok || outcome.Command is null)
            {
                return Results.BadRequest(new { error = outcome.Error ?? "Solicitud WoL inválida." });
            }

            return Results.Ok(new
            {
                queued = true,
                requestId = outcome.Command.RequestId,
                macAddress = outcome.Command.MacAddress,
                broadcastAddress = outcome.Command.BroadcastAddress,
                port = outcome.Command.Port,
                wol = outcome.Wol
            });
        });

        app.MapPost("/api/iot/wake/poll", async (
            HttpRequest httpReq,
            WolRelayPollRequest? req,
            IOptionsMonitor<WatchdogOptions> optsMonitor,
            WatchdogStateStore store,
            CancellationToken ct) =>
        {
            if (!await IsAuthorizedForUserApiAsync(httpReq, optsMonitor.CurrentValue, store, ct))
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var pending = await store.MutateAsync<PendingWakeCommand?>(state =>
            {
                if (!string.IsNullOrWhiteSpace(req?.RelayName))
                    state.WolRelayName = req!.RelayName!.Trim();
                if (!string.IsNullOrWhiteSpace(req?.LocalIp))
                    state.WolRelayLocalIp = req!.LocalIp!.Trim();
                state.WolRelayLastSeenUtc = now;

                if (state.PendingWake is not null && state.PendingWake.ExpiresUtc <= now)
                {
                    state.AddEvent(
                        "WOL_EXPIRED",
                        "Warning",
                        $"La solicitud WoL {state.PendingWake.RequestId} expiró antes de ejecutarse.",
                        now);
                    state.PendingWake = null;
                }

                return state.PendingWake;
            }, ct);

            if (pending is null)
            {
                return Results.Ok(new { hasPendingWake = false, serverTimeUtc = now });
            }

            return Results.Ok(new
            {
                hasPendingWake = true,
                requestId = pending.RequestId,
                macAddress = pending.MacAddress,
                broadcastAddress = pending.BroadcastAddress,
                port = pending.Port,
                requestedBy = pending.RequestedBy,
                requestedUtc = pending.RequestedUtc
            });
        });

        app.MapPost("/api/iot/wake/result", async (
            HttpRequest httpReq,
            WolRelayResultRequest req,
            IOptionsMonitor<WatchdogOptions> optsMonitor,
            WatchdogStateStore store,
            CancellationToken ct) =>
        {
            if (!await IsAuthorizedForUserApiAsync(httpReq, optsMonitor.CurrentValue, store, ct))
                return Results.Unauthorized();

            if (string.IsNullOrWhiteSpace(req.RequestId))
            {
                return Results.BadRequest(new { error = "RequestId es obligatorio." });
            }

            var now = DateTimeOffset.UtcNow;
            await store.MutateAsync(state =>
            {
                var relayName = string.IsNullOrWhiteSpace(req.RelayName)
                    ? (state.WolRelayName ?? "Puente WoL")
                    : req.RelayName.Trim();
                var detail = string.IsNullOrWhiteSpace(req.Detail)
                    ? (req.Succeeded ? "Magic Packet enviado." : "Error al enviar Magic Packet.")
                    : req.Detail.Trim();

                state.WolRelayName = relayName;
                state.WolRelayLastSeenUtc = now;
                state.LastWakeResult = new WolResultRecord(
                    RequestId: req.RequestId.Trim(),
                    CompletedUtc: now,
                    Succeeded: req.Succeeded,
                    RelayName: relayName,
                    Detail: detail);

                if (state.PendingWake is not null &&
                    string.Equals(state.PendingWake.RequestId, req.RequestId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    state.PendingWake = null;
                }

                state.AddEvent(
                    req.Succeeded ? "WOL_DISPATCHED" : "WOL_FAILED",
                    req.Succeeded ? "Info" : "Warning",
                    $"[Puente {relayName}] {detail}",
                    now);

                return 0;
            }, ct);

            return Results.Ok(new { recorded = true });
        });
    }

    private static object BuildWolSnapshot(WatchdogState s, DateTimeOffset now)
    {
        var hasRelay = s.WolRelayLastSeenUtc.HasValue;
        var relaySecondsAgo = hasRelay
            ? Math.Max(0, (int)(now - s.WolRelayLastSeenUtc!.Value).TotalSeconds)
            : (int?)null;
        var relayOnline = hasRelay && (now - s.WolRelayLastSeenUtc!.Value) <= TimeSpan.FromSeconds(45);
        var activePending = s.PendingWake is not null && s.PendingWake.ExpiresUtc > now
            ? s.PendingWake
            : null;

        return new
        {
            macAddress = s.WolTarget?.MacAddress,
            broadcastAddress = s.WolTarget?.BroadcastAddress,
            port = s.WolTarget?.Port ?? 9,
            relayOnline,
            relayName = s.WolRelayName,
            relayLocalIp = s.WolRelayLocalIp,
            relayLastSeenUtc = s.WolRelayLastSeenUtc,
            relaySecondsAgo,
            pendingRequestId = activePending?.RequestId,
            pendingRequestedUtc = activePending?.RequestedUtc,
            lastResult = s.LastWakeResult is null
                ? null
                : new
                {
                    requestId = s.LastWakeResult.RequestId,
                    completedUtc = s.LastWakeResult.CompletedUtc,
                    succeeded = s.LastWakeResult.Succeeded,
                    relayName = s.LastWakeResult.RelayName,
                    detail = s.LastWakeResult.Detail
                }
        };
    }

    private static string? NormalizeMac(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var parts = raw.Trim().Split(['-', ':'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 6)
            return null;

        var bytes = new byte[6];
        for (var i = 0; i < 6; i++)
        {
            if (parts[i].Length != 2 || !byte.TryParse(parts[i], System.Globalization.NumberStyles.HexNumber, null, out bytes[i]))
                return null;
        }

        return string.Join("-", bytes.Select(b => b.ToString("X2")));
    }

    private static string LoadDashboardHtml()
    {
        var assembly = typeof(HostedCloudWatchdog).Assembly;
        using var stream = assembly.GetManifestResourceStream("DetectorIot.CloudWatchdog.Dashboard.html");
        if (stream is null)
        {
            return "<!DOCTYPE html><html><body><h1>Detector IoT Cloud</h1><p>Dashboard resource missing.</p></body></html>";
        }
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static bool FixedEquals(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;
        var ba = Encoding.UTF8.GetBytes(a.Trim());
        var bb = Encoding.UTF8.GetBytes(b.Trim());
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    private static string? ExtractToken(HttpRequest req)
    {
        if (req.Headers.TryGetValue("X-Api-Token", out var h) && !string.IsNullOrWhiteSpace(h))
            return h.ToString().Trim();
        if (req.Headers.TryGetValue("Authorization", out var auth))
        {
            var raw = auth.ToString().Trim();
            if (raw.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return raw["Bearer ".Length..].Trim();
        }
        if (req.Query.TryGetValue("token", out var q) && !string.IsNullOrWhiteSpace(q))
            return q.ToString().Trim();
        return null;
    }

    private static async Task<bool> IsAuthorizedForUserApiAsync(HttpRequest req, WatchdogOptions opts, WatchdogStateStore store, CancellationToken ct)
    {
        var token = ExtractToken(req);
        if (string.IsNullOrWhiteSpace(token))
            return false;
        if (FixedEquals(opts.SharedSecret, token))
            return true;
        var synced = await store.ReadAsync(s => s.SyncedApiToken, ct);
        return FixedEquals(synced, token);
    }
}
