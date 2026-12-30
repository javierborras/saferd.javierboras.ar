using System.Text.Json.Serialization;
using DetectorIot.Service.Api;
using DetectorIot.Service.Application;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Infrastructure;
using DetectorIot.Service.Infrastructure.Network;
using DetectorIot.Service.Infrastructure.Notifications;
using DetectorIot.Service.Infrastructure.Persistence;
using DetectorIot.Service.Infrastructure.PortWatch;
using DetectorIot.Service.Infrastructure.Power;
using DetectorIot.Service.Workers;

// Load optional .env before CreateBuilder so Smtp__* / CloudHeartbeat__* bind from environment.
EnvFileLoader.Load();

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
    options.ServiceName = "DetectorIotService";
});

// Bind strongly-typed options
builder.Services.Configure<MonitorOptions>(builder.Configuration.GetSection(MonitorOptions.SectionName));
builder.Services.Configure<CloudHeartbeatOptions>(builder.Configuration.GetSection(CloudHeartbeatOptions.SectionName));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.Configure<PortWatchOptions>(builder.Configuration.GetSection(PortWatchOptions.SectionName));

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

// Configure Kestrel listen URL from Monitor:ListenUrl
var listenUrl = builder.Configuration.GetValue<string>("Monitor:ListenUrl") ?? "http://127.0.0.1:5055";
builder.WebHost.UseUrls(listenUrl);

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

// Notifications (OCP: add more INotificationChannel implementations anytime)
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
builder.Services.AddHttpClient<IPortWatchClient, PortWatchHttpClient>((sp, client) =>
{
    var timeout = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PortWatchOptions>>().Value.TimeoutSeconds;
    client.Timeout = TimeSpan.FromSeconds(Math.Max(2, timeout));
});
builder.Services.AddSingleton<IPortWatchIntegrationService, PortWatchIntegrationService>();

// Background workers
builder.Services.AddHostedService<DiscoveryWorker>();
builder.Services.AddHostedService<CascadeCheckWorker>();
builder.Services.AddHostedService<DailyHealthReportWorker>();
builder.Services.AddHostedService<CloudHeartbeatWorker>();

var app = builder.Build();

// Initialize SQLite schema before starting background loops
var dbInit = app.Services.GetRequiredService<SqliteDatabaseInitializer>();
await dbInit.InitializeAsync(CancellationToken.None);

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var fileName = ctx.File.Name;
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
app.UseCors();
app.UseMiddleware<RemoteAccessAuthMiddleware>();
app.MapDashboardEndpoints();

app.Run();
