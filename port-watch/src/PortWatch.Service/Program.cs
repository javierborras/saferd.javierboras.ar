using System.Text.Json.Serialization;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;
using PortWatch.Infrastructure;
using PortWatch.Infrastructure.Firewall;
using PortWatch.Infrastructure.Integration;
using PortWatch.Infrastructure.Network;
using PortWatch.Infrastructure.Persistence;
using PortWatch.Infrastructure.Security;
using PortWatch.Service;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "PortWatchService";
});

builder.Services.Configure<PortWatchOptions>(builder.Configuration.GetSection(PortWatchOptions.SectionName));

var listenUrl = builder.Configuration.GetValue<string>("PortWatch:ListenUrl") ?? "http://127.0.0.1:5056";
builder.WebHost.UseUrls(listenUrl);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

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
builder.Services.AddHttpClient<IDetectorIotNotifier, DetectorIotNotifier>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<IPortWatchCoordinator, PortWatchCoordinator>();
builder.Services.AddHostedService<PortScanWorker>();
builder.Services.AddHostedService<BanMaintenanceWorker>();

var app = builder.Build();

var store = app.Services.GetRequiredService<SqlitePortWatchStore>();
await store.InitializeAsync(CancellationToken.None);

app.MapGet("/api/status", async (IPortWatchCoordinator coordinator, CancellationToken ct) =>
    Results.Ok(await coordinator.GetStatusAsync(ct)));

app.MapPost("/api/scan", async (IPortWatchCoordinator coordinator, CancellationToken ct) =>
    Results.Ok(await coordinator.ScanAsync(ct)));

app.MapGet("/api/bans", async (IBanService bans, CancellationToken ct) =>
    Results.Ok(await bans.GetActiveBansAsync(ct)));

app.MapPost("/api/bans/unban", async (UnbanRequest request, IBanService bans, CancellationToken ct) =>
{
    var removed = await bans.UnbanAsync(request.IpAddress, ct);
    return removed ? Results.Ok(new { unbanned = true }) : Results.NotFound(new { unbanned = false });
});

app.Run();

internal sealed record UnbanRequest(string IpAddress);
