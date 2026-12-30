using System.Text.Json.Serialization;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;
using PortWatch.Infrastructure;
using PortWatch.Infrastructure.Firewall;
using DetectorIot.Service.Application;
using PortWatch.Infrastructure.Network;
using PortWatch.Infrastructure.Persistence;
using PortWatch.Infrastructure.Security;
using PortWatch.Service;

internal static class PortModule
{
    public static void AddPorts(this WebApplicationBuilder builder, bool workers)
    {
        builder.Services.Configure<PortWatchOptions>(builder.Configuration.GetSection(PortWatchOptions.SectionName));

        builder.Services.AddSingleton<ISystemClock, SystemClock>();
        builder.Services.AddSingleton<SqlitePortWatchStore>();
        builder.Services.AddSingleton<IPortSnapshotStore>(sp => sp.GetRequiredService<SqlitePortWatchStore>());
        builder.Services.AddSingleton<IPortEventRepository>(sp => sp.GetRequiredService<SqlitePortWatchStore>());
        builder.Services.AddSingleton<IBanRepository>(sp => sp.GetRequiredService<SqlitePortWatchStore>());
        builder.Services.AddSingleton<IPortSnapshotReader, WindowsPortSnapshotReader>();
        builder.Services.AddSingleton<IPortChangeDetector, PortSnapshotDiffer>();
        builder.Services.AddSingleton<IPortAlertPolicy, PortAlertPolicy>();
        builder.Services.AddSingleton<IFailedLogonReader, EventLogFailedLogonReader>();
        builder.Services.AddSingleton<IFirewallBanEnforcer, WindowsFirewallBanEnforcer>();
        builder.Services.AddSingleton<BanDecisionPolicy>();
        builder.Services.AddSingleton<IBanService, BanService>();
        builder.Services.AddSingleton<IPortEventSink, PortEventSink>();
        builder.Services.AddSingleton<IDetectorIotNotifier, LocalNotifier>();
        builder.Services.AddSingleton<IPortWatchCoordinator, PortWatchCoordinator>();
        if (workers)
        {
            builder.Services.AddHostedService<PortScanWorker>();
            if (builder.Configuration.GetValue<bool>("PortWatch:AutoBanEnabled"))
                builder.Services.AddHostedService<BanMaintenanceWorker>();
        }
    }

    public static void MapPorts(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", async (IPortWatchCoordinator coordinator, CancellationToken ct) =>
            Results.Ok(await coordinator.GetStatusAsync(ct)));

        app.MapPost("/api/scan", async (IPortWatchCoordinator coordinator, CancellationToken ct) =>
            Results.Ok(await coordinator.ScanAsync(ct)));

        app.MapGet("/api/bans", async (IBanService bans, CancellationToken ct) =>
            Results.Ok(await bans.GetActiveBansAsync(ct)));

        app.MapPost("/api/bans/unban", async (HttpContext context, UnbanRequest request, IBanService bans, CancellationToken ct) =>
        {
            if (!context.RequestServices.GetRequiredService<IConfiguration>().GetValue<bool>("PortWatch:AutoBanEnabled")) return Results.StatusCode(403);
            var removed = await bans.UnbanAsync(request.IpAddress, ct);
            return removed ? Results.Ok(new { unbanned = true }) : Results.NotFound(new { unbanned = false });
        });

    }
}

internal sealed record UnbanRequest(string IpAddress);
