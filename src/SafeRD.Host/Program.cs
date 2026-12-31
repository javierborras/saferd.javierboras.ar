using System.Text.Json.Serialization;
using DetectorIot.Service.Api;
using DetectorIot.Service.Application;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Infrastructure;
using DetectorIot.Service.Infrastructure.Network;
using DetectorIot.Service.Infrastructure.Notifications;
using DetectorIot.Service.Infrastructure.Persistence;

using DetectorIot.Service.Infrastructure.Power;
using DetectorIot.Service.Workers;

// Load optional .env before CreateBuilder so Smtp__* / CloudHeartbeat__* bind from environment.
if (args.Contains("--nat-only"))
{
    await NatListener.ListenAsync(CancellationToken.None);
    return;
}
if (!args.Contains("--offline=true")) EnvFileLoader.Load();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

// Load optional local configuration (holds SMTP secrets, excluded from git)
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Support running as a Windows Service (Session 0) as well as console mode
builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "SafeRD";
});

// Bind strongly-typed options
builder.Services.Configure<MonitorOptions>(builder.Configuration.GetSection(MonitorOptions.SectionName));
builder.Services.Configure<CloudHeartbeatOptions>(builder.Configuration.GetSection(CloudHeartbeatOptions.SectionName));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.Configure<PortWatchOptions>(builder.Configuration.GetSection(PortWatchOptions.SectionName));

static int LocalPort(IConfiguration config, string key)
{
    var uri = new Uri(config[key] ?? throw new InvalidOperationException(key));
    if (uri.Scheme != "http" || uri.Host != "127.0.0.1" || uri.Port <= 0)
        throw new InvalidOperationException(key);
    return uri.Port;
}

var dashboard = LocalPort(builder.Configuration, "Monitor:ListenUrl");
var ports = LocalPort(builder.Configuration, "PortWatch:ListenUrl");
if (dashboard == ports || builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
    throw new InvalidOperationException("Revisar listeners locales");
builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(System.Net.IPAddress.Loopback, dashboard);
    server.Listen(System.Net.IPAddress.Loopback, ports);
});
var workers = !args.Contains("--offline=true");
builder.AddPorts(workers);
if (workers && builder.Configuration.GetValue<bool>("NatEnabled"))
    builder.Services.AddHostedService<NatListener>();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// --- Dependency Injection (SOLID Composition Root) ---
builder.Services.AddSingleton<ISystemClock, SystemClock>();

// Persistence (SQLite)
builder.Services.AddSingleton<SqliteConnectionFactory>();
builder.Services.AddSingleton<SqliteDatabaseInitializer>();
builder.Services.AddSingleton<IDeviceRepository, SqliteDeviceRepository>();
builder.Services.AddSingleton<IEventRepository, SqliteEventRepository>();
builder.Services.AddSingleton<IStateRepository, SqliteStateRepository>();
builder.Services.AddSingleton<IPushSubscriptionRepository, SqlitePushSubscriptionRepository>();
builder.Services.AddSingleton<IVapidKeyProvider, SqliteVapidKeyProvider>();
builder.Services.AddSingleton<IApiTokenProvider, SqliteApiTokenProvider>();

// Network probes & discovery
builder.Services.AddSingleton<IcmpCanaryProbe>();
builder.Services.AddSingleton<TcpCanaryProbe>();
builder.Services.AddSingleton<ICanaryProbe, HybridCanaryProbe>();
builder.Services.AddSingleton<IGatewayGuard, GatewayGuard>();
builder.Services.AddSingleton<ILanScanner, ArpLanScanner>();

// Keep heartbeat and subscription secrets on their configured origins.
builder.Services.AddHttpClient("notifications")
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<Func<HttpClient>>(services =>
{
    var factory = services.GetRequiredService<IHttpClientFactory>();
    return () => factory.CreateClient("notifications");
});
builder.Services.AddSingleton<INotificationChannel, SmtpNotificationChannel>();
builder.Services.AddSingleton<INotificationChannel, WebPushNotificationChannel>();
builder.Services.AddSingleton<INotificationDispatcher, NotificationDispatcher>();
builder.Services.AddSingleton<IPowerPolicyManager, WindowsPowerPolicyManager>();
builder.Services.AddSingleton<ICloudHeartbeatService, CloudHeartbeatService>();

// Application services (SRP)
builder.Services.AddSingleton<ICanaryQueueSelector, CanaryQueueSelector>();
builder.Services.AddSingleton<IOutageStateMachine, OutageStateMachine>();
builder.Services.AddSingleton<IDiscoveryService, DiscoveryService>();
builder.Services.AddSingleton<ICascadeCheckService, CascadeCheckService>();
builder.Services.AddSingleton<IDailyHealthReportService, DailyHealthReportService>();
builder.Services.AddSingleton<IOutageMonitorCoordinator, OutageMonitorCoordinator>();
builder.Services.AddSingleton<IPortWatchClient, LocalPortStatus>();
builder.Services.AddSingleton<IPortWatchIntegrationService, PortWatchIntegrationService>();

if (workers)
{
    builder.Services.AddHostedService<DiscoveryWorker>();
    builder.Services.AddHostedService<CascadeCheckWorker>();
    builder.Services.AddHostedService<DailyHealthReportWorker>();
    builder.Services.AddHostedService<CloudHeartbeatWorker>();

}
var app = builder.Build();

// Initialize SQLite schema before starting background loops
var dbInit = app.Services.GetRequiredService<SqliteDatabaseInitializer>();
await dbInit.InitializeAsync(CancellationToken.None);

await app.Services.GetRequiredService<global::PortWatch.Infrastructure.Persistence.SqlitePortWatchStore>().InitializeAsync(default);
app.Use(async (context, next) =>
{
    var request = context.Request;
    var forwarded = request.Headers.ContainsKey("X-Forwarded-For") ||
        request.Headers.ContainsKey("CF-Connecting-IP") || request.Headers.ContainsKey("Forwarded");
    if ((context.Connection.LocalPort == ports && forwarded) ||
        request.Host.Host is not ("127.0.0.1" or "localhost") ||
        (request.Headers.Origin.Count > 0 && request.Headers.Origin != $"http://{request.Host}"))
    {
        context.Response.StatusCode = 403;
        return;
    }
    await next();
});
app.MapWhen(ctx => ctx.Connection.LocalPort == ports, branch =>
{
    branch.UseRouting();
    branch.UseMiddleware<RemoteAccessAuthMiddleware>();
    branch.UseEndpoints(routes =>
    {
        routes.MapPorts();
        routes.MapGet("/healthz", () => Results.NoContent());
    });
});
app.UseRouting();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var fileName = ctx.File.Name;
        if (fileName == "mobile.html")
        {
            ctx.Context.Response.Headers.ContentSecurityPolicy =
                "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
        }
        if (fileName.Equals("sw.js", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("mobile.html", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("index.html", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("manifest.webmanifest", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
            ctx.Context.Response.Headers.Pragma = "no-cache";
            ctx.Context.Response.Headers.Expires = "0";
        }
    }
});

app.UseMiddleware<RemoteAccessAuthMiddleware>();
app.MapDashboardEndpoints();
app.MapGet("/healthz", () => Results.NoContent());

app.Run();
