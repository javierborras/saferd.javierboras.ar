using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using DetectorIot.Service.Application;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using DetectorIot.Service.Infrastructure;
using DetectorIot.Service.Infrastructure.Notifications;
using DetectorIot.Service.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

public class DeliveryTests
{
    private sealed class Capture : HttpMessageHandler
    {
        public bool Heartbeat { get; private set; }
        public bool Push { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https", request.RequestUri!.Scheme);
            if (request.RequestUri.AbsolutePath == "/api/iot/heartbeat")
            {
                Assert.True(request.Headers.Contains("X-Heartbeat-Key"));
                using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                Assert.Equal(1, payload.RootElement.GetProperty("pushSubscriptions").GetArrayLength());
                Assert.False(payload.RootElement.TryGetProperty("apiToken", out _));
                Heartbeat = true;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") };
            }
            Assert.Equal("/push", request.RequestUri.AbsolutePath);
            Assert.NotEmpty(await request.Content!.ReadAsByteArrayAsync(token));
            Push = true;
            return new HttpResponseMessage(HttpStatusCode.Created);
        }
    }

    [Fact]
    public async Task SyntheticDeviceReceivesPushAndAppearsInHeartbeat()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var capture = new Capture();
            var services = new ServiceCollection();
            services.AddLogging();
            services.Configure<MonitorOptions>(o => o.DatabasePath = Path.Combine(dir.FullName, "test.db"));
            services.Configure<CloudHeartbeatOptions>(o =>
            {
                o.BaseUrl = "https://watch.invalid";
                o.Enabled = true;
                o.SharedSecret = Guid.NewGuid().ToString();
            });
            services.AddSingleton<Func<HttpClient>>(() => new HttpClient(capture, false));
            services.AddSingleton<ISystemClock, SystemClock>();
            services.AddSingleton<SqliteConnectionFactory>();
            services.AddSingleton<SqliteDatabaseInitializer>();
            services.AddSingleton<IStateRepository, SqliteStateRepository>();
            services.AddSingleton<IEventRepository, SqliteEventRepository>();
            services.AddSingleton<IDeviceRepository, SqliteDeviceRepository>();
            services.AddSingleton<ICanaryQueueSelector, CanaryQueueSelector>();
            services.AddSingleton<IPushSubscriptionRepository, SqlitePushSubscriptionRepository>();
            services.AddSingleton<IVapidKeyProvider, SqliteVapidKeyProvider>();
            services.AddSingleton<IApiTokenProvider, SqliteApiTokenProvider>();
            services.AddSingleton<WebPushNotificationChannel>();
            services.AddSingleton<CloudHeartbeatService>();
            using var provider = services.BuildServiceProvider();
            await provider.GetRequiredService<SqliteDatabaseInitializer>().InitializeAsync(default);
            using var device = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var point = device.ExportParameters(false).Q;
            var subscription = new PushSubscriptionRecord("https://push.invalid/push",
                System.Buffers.Text.Base64Url.EncodeToString([4, ..point.X!, ..point.Y!]),
                System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)), "test", DateTimeOffset.UtcNow);
            await provider.GetRequiredService<IPushSubscriptionRepository>().UpsertAsync(subscription, default);
            await provider.GetRequiredService<WebPushNotificationChannel>().SendAsync(
                new NotificationMessage(NotificationKind.Test, "test", "test", DateTimeOffset.UtcNow), default);
            Assert.True(await provider.GetRequiredService<CloudHeartbeatService>().SendHeartbeatAsync(default));
            Assert.True(capture.Heartbeat && capture.Push);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            dir.Delete(true);
        }
    }
}
