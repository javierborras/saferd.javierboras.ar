using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using DetectorIot.Service.Infrastructure.Network;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Api;

public static class DashboardEndpoints
{
    public sealed record UpdateDeviceStatusRequest(CanaryStatus Status, string? Reason);
    public sealed record PushSubscribeRequest(string Endpoint, string P256dh, string Auth, string? DeviceLabel);
    public sealed record PushUnsubscribeRequest(string Endpoint);
    public sealed record AcknowledgeOutageRequest(string? Source);

    public static WebApplication MapDashboardEndpoints(this WebApplication app)
    {
        app.MapGet("/mobile", () => Results.Redirect("/mobile.html"));

        var api = app.MapGroup("/api");

        api.MapGet("/status", async (IOutageMonitorCoordinator coordinator, CancellationToken ct) =>
        {
            var snapshot = await coordinator.GetHealthSnapshotAsync(ct);
            return Results.Ok(snapshot);
        });

        api.MapGet("/ports", async (IPortWatchIntegrationService portWatch, CancellationToken ct) =>
        {
            var status = await portWatch.GetStatusAsync(ct);
            return Results.Ok(status);
        });

        api.MapPost("/integrations/portwatch", async (
            PortWatchIngestRequest request,
            HttpContext httpContext,
            IPortWatchIntegrationService portWatch,
            CancellationToken ct) =>
        {
            var remoteIp = httpContext.Connection.RemoteIpAddress;
            if (remoteIp is null || !System.Net.IPAddress.IsLoopback(remoteIp) ||
                httpContext.Request.Headers.ContainsKey("CF-Connecting-IP") ||
                httpContext.Request.Headers.ContainsKey("X-Forwarded-For"))
            {
                return Results.Json(new { error = "La integración de Port Watch solo acepta llamadas locales." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            if (string.IsNullOrWhiteSpace(request.Message) || string.IsNullOrWhiteSpace(request.Kind))
            {
                return Results.BadRequest(new { error = "Evento de puerto incompleto." });
            }

            await portWatch.IngestAsync(request, ct);
            return Results.Ok(new { accepted = true });
        });

        api.MapPost("/scan", async (IOutageMonitorCoordinator coordinator, CancellationToken ct) =>
        {
            var summary = await coordinator.TriggerScanAsync(force: true, ct);
            return Results.Ok(summary);
        });

        api.MapPost("/check", async (IOutageMonitorCoordinator coordinator, CancellationToken ct) =>
        {
            var outcome = await coordinator.TriggerCheckAsync(ct);
            return Results.Ok(outcome);
        });

        api.MapPost("/devices/{id}/status", async (string id, UpdateDeviceStatusRequest req, IOutageMonitorCoordinator coordinator, CancellationToken ct) =>
        {
            var decodedId = Uri.UnescapeDataString(id);
            var ok = await coordinator.SetDeviceStatusAsync(decodedId, req.Status, req.Reason, ct);
            return ok ? Results.Ok(new { updated = true }) : Results.NotFound();
        });

        api.MapPost("/outage/ack", async (AcknowledgeOutageRequest? req, IOutageMonitorCoordinator coordinator, ISystemClock clock, CancellationToken ct) =>
        {
            var ok = await coordinator.AcknowledgeOutageAsync(req?.Source ?? "App Móvil", notifyCloud: true, ct);
            return Results.Ok(new { acknowledged = ok, timestampUtc = clock.UtcNow });
        });

        api.MapPost("/notifications/test", async (IOutageMonitorCoordinator coordinator, CancellationToken ct) =>
        {
            await coordinator.SendTestNotificationAsync(ct);
            return Results.Ok(new { sent = true });
        });

        api.MapPost("/notifications/test-push", async (
            IPushSubscriptionRepository repo,
            IEnumerable<INotificationChannel> channels,
            IEventRepository eventRepo,
            ISystemClock clock,
            CancellationToken ct) =>
        {
            var subs = await repo.GetAllAsync(ct);
            if (subs.Count == 0)
            {
                return Results.BadRequest(new { error = "No hay ningún celular registrado en el servidor. Tocá 'Re-vincular Push'." });
            }

            var webPushChannel = channels.FirstOrDefault(c =>
                string.Equals(c.ChannelName, "WebPush", StringComparison.OrdinalIgnoreCase));
            if (webPushChannel is null || !webPushChannel.IsEnabled)
            {
                return Results.Json(new { sent = false, error = "El canal WebPush no está disponible o está deshabilitado." },
                    statusCode: StatusCodes.Status502BadGateway);
            }

            var now = clock.UtcNow;
            var msg = new NotificationMessage(
                NotificationKind.Test,
                "[Prueba Push] Detector IoT ⚡",
                $"Push de alta prioridad recibido ({clock.LocalNow:HH:mm:ss}). ¡Tu celular está listo para alertas!",
                now,
                TargetChannel: "WebPush");

            try
            {
                await webPushChannel.SendAsync(msg, ct);
                await eventRepo.AppendAsync(
                    "NOTIFICATION_SENT",
                    "Info",
                    $"[WebPush] {msg.Subject}",
                    null,
                    now,
                    ct);
                return Results.Ok(new { sent = true, devices = subs.Count });
            }
            catch (Exception ex)
            {
                await eventRepo.AppendAsync(
                    "NOTIFICATION_FAILED",
                    "Error",
                    "[WebPush] Falló envío de prueba",
                    ex.Message,
                    now,
                    ct);
                return Results.Json(new { sent = false, error = ex.Message },
                    statusCode: StatusCodes.Status502BadGateway);
            }
        });

        api.MapPost("/notifications/daily", async (IOutageMonitorCoordinator coordinator, CancellationToken ct) =>
        {
            await coordinator.SendDailyReportNowAsync(ct);
            return Results.Ok(new { sent = true });
        });

        // --- Mobile PWA & Web Push (VAPID) endpoints ---
        api.MapGet("/push/public-key", async (IVapidKeyProvider vapid, CancellationToken ct) =>
        {
            var keys = await vapid.GetOrCreateKeysAsync(ct);
            return Results.Ok(new { publicKey = keys.PublicKey });
        });

        api.MapGet("/push/subscriptions", async (IPushSubscriptionRepository repo, CancellationToken ct) =>
        {
            var subs = await repo.GetAllAsync(ct);
            return Results.Ok(subs.Select(s => new { s.Endpoint, s.DeviceLabel, s.CreatedUtc }));
        });

        api.MapPost("/push/subscribe", async (
            PushSubscribeRequest req,
            IPushSubscriptionRepository repo,
            ICloudHeartbeatService cloudHeartbeat,
            ISystemClock clock,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Endpoint) || string.IsNullOrWhiteSpace(req.P256dh) || string.IsNullOrWhiteSpace(req.Auth))
            {
                return Results.BadRequest(new { error = "Suscripción Web Push incompleta." });
            }

            await repo.UpsertAsync(new PushSubscriptionRecord(req.Endpoint.Trim(), req.P256dh.Trim(), req.Auth.Trim(), req.DeviceLabel?.Trim(), clock.UtcNow), ct);
            cloudHeartbeat.TriggerImmediateSync();
            return Results.Ok(new { subscribed = true });
        });

        api.MapPost("/push/unsubscribe", async (
            PushUnsubscribeRequest req,
            IPushSubscriptionRepository repo,
            ICloudHeartbeatService cloudHeartbeat,
            CancellationToken ct) =>
        {
            if (!string.IsNullOrWhiteSpace(req.Endpoint))
            {
                await repo.DeleteByEndpointAsync(req.Endpoint.Trim(), ct);
                cloudHeartbeat.TriggerImmediateSync();
            }
            return Results.Ok(new { unsubscribed = true });
        });

        api.MapGet("/mobile/pairing", async (
            HttpContext httpContext,
            IApiTokenProvider tokenProvider,
            IPushSubscriptionRepository repo,
            IOptions<MonitorOptions> options,
            CancellationToken ct) =>
        {
            var token = await tokenProvider.GetOrCreateTokenAsync(ct);
            var subs = await repo.GetAllAsync(ct);
            var configuredBase = options.Value.PublicBaseUrl?.Trim().TrimEnd('/');
            var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
                ? $"{httpContext.Request.Scheme}://{httpContext.Request.Host}"
                : configuredBase;
            var mobileUrl = $"{baseUrl}/mobile.html#token={Uri.EscapeDataString(token)}";
            var wolTarget = LocalWolTargetResolver.ResolvePrimaryTarget();

            return Results.Ok(new
            {
                apiToken = token,
                publicBaseUrl = baseUrl,
                mobileUrl,
                subscriptionCount = subs.Count,
                wolTarget
            });
        });

        return app;
    }
}
