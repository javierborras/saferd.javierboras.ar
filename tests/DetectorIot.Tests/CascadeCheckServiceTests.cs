using DetectorIot.Service.Application;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace DetectorIot.Tests;

public sealed class CascadeCheckServiceTests
{
    private sealed class FakeClock(DateTimeOffset now) : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
        public DateTimeOffset LocalNow => UtcNow;
    }

    private sealed class InMemoryDeviceRepo(IEnumerable<CanaryDevice> seed) : IDeviceRepository
    {
        private readonly Dictionary<string, CanaryDevice> _map = seed.ToDictionary(d => d.Id);
        public Task<IReadOnlyList<CanaryDevice>> GetAllAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<CanaryDevice>>(_map.Values.ToList());
        public Task<CanaryDevice?> GetByIdAsync(string id, CancellationToken ct) => Task.FromResult(_map.GetValueOrDefault(id));
        public Task UpsertAsync(CanaryDevice device, CancellationToken ct) { _map[device.Id] = device; return Task.CompletedTask; }
        public Task UpdateStatusAsync(string id, CanaryStatus status, string? reason, CancellationToken ct) { _map[id].Status = status; return Task.CompletedTask; }
    }

    private sealed class InMemoryStateRepo : IStateRepository
    {
        public PersistedMonitorState Current { get; set; } = new(MonitorState.Online, null, null, null, null, null);
        public Task<PersistedMonitorState> GetAsync(CancellationToken ct) => Task.FromResult(Current);
        public Task SaveAsync(PersistedMonitorState expected, PersistedMonitorState state, CancellationToken ct) { Current = state; return Task.CompletedTask; }
    }

    private sealed class InMemoryEventRepo : IEventRepository
    {
        public List<MonitorEvent> Events { get; } = [];
        public Task AppendAsync(string eventType, string severity, string message, string? details, DateTimeOffset ts, CancellationToken ct)
        {
            Events.Add(new MonitorEvent(Events.Count + 1, ts, eventType, severity, message, details));
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<MonitorEvent>> GetRecentAsync(int limit, CancellationToken ct) => Task.FromResult<IReadOnlyList<MonitorEvent>>(Events.TakeLast(limit).ToList());
        public Task<IReadOnlyList<MonitorEvent>> GetSinceAsync(DateTimeOffset sinceUtc, CancellationToken ct) => Task.FromResult<IReadOnlyList<MonitorEvent>>(Events.Where(e => e.TimestampUtc >= sinceUtc).ToList());
    }

    private sealed class FakeProbe(Func<string, bool> isUpPredicate) : ICanaryProbe
    {
        public List<string> ProbedIps { get; } = [];
        public string ProtocolName => "FAKE";
        public Task<ProbeResult> ProbeAsync(string ip, int? port, int timeoutMs, CancellationToken ct)
        {
            ProbedIps.Add(ip);
            var up = isUpPredicate(ip);
            return Task.FromResult(new ProbeResult(ip, up, ProtocolName, up ? 12 : null, up ? "OK" : "TimedOut"));
        }
    }

    private sealed class FakeGateway(bool isUp) : IGatewayGuard
    {
        public Task<(bool IsReachable, string? GatewayIp, string Detail)> CheckGatewayAsync(CancellationToken ct) =>
            Task.FromResult<(bool, string?, string)>((isUp, "192.168.68.1", isUp ? "OK" : "TimedOut"));
    }

    private sealed class SpyNotifier : INotificationDispatcher
    {
        public List<NotificationMessage> Sent { get; } = [];
        public Task DispatchAsync(NotificationMessage message, CancellationToken ct) { Sent.Add(message); return Task.CompletedTask; }
    }

    private sealed class SpyPowerPolicyManager : IPowerPolicyManager
    {
        public bool IsEnabled => true;
        public string ActiveSchemeGuid { get; set; } = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        public int SwitchToPowerSaverCalls { get; private set; }
        public int RestoreCalls { get; private set; }
        public string? LastRestoredGuid { get; private set; }

        public Task<(string? SchemeGuid, string? SchemeName)> GetActiveSchemeAsync(CancellationToken ct) =>
            Task.FromResult<(string?, string?)>((ActiveSchemeGuid, ActiveSchemeGuid == "a1841308-3541-4fab-bc81-f71556f20b4a" ? "Power saver" : "High performance"));

        public Task<PowerPolicyActionResult> SwitchToPowerSaverAsync(CancellationToken ct)
        {
            SwitchToPowerSaverCalls++;
            ActiveSchemeGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
            return Task.FromResult(new PowerPolicyActionResult(true, true, "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", "a1841308-3541-4fab-bc81-f71556f20b4a", "Switched to Power saver"));
        }

        public Task<PowerPolicyActionResult> RestorePreviousSchemeAsync(string? previousSchemeGuid, CancellationToken ct)
        {
            RestoreCalls++;
            LastRestoredGuid = previousSchemeGuid;
            ActiveSchemeGuid = previousSchemeGuid ?? "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
            return Task.FromResult(new PowerPolicyActionResult(true, true, "a1841308-3541-4fab-bc81-f71556f20b4a", previousSchemeGuid, "Restored"));
        }
    }

    private static List<CanaryDevice> SeedDevices(int count)
    {
        var now = DateTimeOffset.UtcNow;
        return Enumerable.Range(1, count).Select(i => new CanaryDevice
        {
            Id = $"MAC-{i}",
            IpAddress = $"192.168.68.{100 + i}",
            ReliabilityScore = 100 - i,
            FirstSeenUtc = now,
            LastSeenUtc = now
        }).ToList();
    }

    [Fact]
    public async Task CascadeCheck_ShortCircuitsOnFirstUpCanary()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 5, FastConfirmDelaySeconds = 0 });
        var probe = new FakeProbe(_ => true);
        var notifier = new SpyNotifier();
        var svc = new CascadeCheckService(
            new InMemoryDeviceRepo(SeedDevices(5)),
            new InMemoryStateRepo(),
            new InMemoryEventRepo(),
            new CanaryQueueSelector(opts),
            probe,
            new FakeGateway(true),
            new OutageStateMachine(opts),
            notifier,
            new SpyPowerPolicyManager(),
            new FakeClock(DateTimeOffset.UtcNow),
            opts,
            NullLogger<CascadeCheckService>.Instance);

        var outcome = await svc.RunCascadeCheckAsync(CancellationToken.None);

        Assert.Equal(MonitorState.Online, outcome.CurrentState);
        Assert.Single(probe.ProbedIps);
        Assert.Equal("192.168.68.101", probe.ProbedIps[0]);
        Assert.Empty(notifier.Sent);
    }

    [Fact]
    public async Task CascadeCheck_FallsBackToSecondCanaryWhenFirstIsDown()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 5, FastConfirmDelaySeconds = 0 });
        var probe = new FakeProbe(ip => ip != "192.168.68.101");
        var notifier = new SpyNotifier();
        var svc = new CascadeCheckService(
            new InMemoryDeviceRepo(SeedDevices(5)),
            new InMemoryStateRepo(),
            new InMemoryEventRepo(),
            new CanaryQueueSelector(opts),
            probe,
            new FakeGateway(true),
            new OutageStateMachine(opts),
            notifier,
            new SpyPowerPolicyManager(),
            new FakeClock(DateTimeOffset.UtcNow),
            opts,
            NullLogger<CascadeCheckService>.Instance);

        var outcome = await svc.RunCascadeCheckAsync(CancellationToken.None);

        Assert.Equal(MonitorState.Online, outcome.CurrentState);
        Assert.Equal(2, probe.ProbedIps.Count);
        Assert.Empty(notifier.Sent);
    }

    [Fact]
    public async Task CascadeCheck_AllKDownAndGatewayUp_SendsOutageEmailAndSwitchesToPowerSaver()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 3, MinimumCanariesForOutage = 2, FastConfirmDelaySeconds = 0 });
        var stateRepo = new InMemoryStateRepo();
        var probe = new FakeProbe(_ => false);
        var notifier = new SpyNotifier();
        var power = new SpyPowerPolicyManager();
        var svc = new CascadeCheckService(
            new InMemoryDeviceRepo(SeedDevices(5)),
            stateRepo,
            new InMemoryEventRepo(),
            new CanaryQueueSelector(opts),
            probe,
            new FakeGateway(true),
            new OutageStateMachine(opts),
            notifier,
            power,
            new FakeClock(DateTimeOffset.UtcNow),
            opts,
            NullLogger<CascadeCheckService>.Instance);

        var outcome = await svc.RunCascadeCheckAsync(CancellationToken.None);

        Assert.Equal(MonitorState.Outage, outcome.CurrentState);
        Assert.Equal(3, outcome.DownCount);
        Assert.Single(notifier.Sent);
        Assert.Equal(NotificationKind.OutageDetected, notifier.Sent[0].Kind);
        Assert.Equal(1, power.SwitchToPowerSaverCalls);
        Assert.Equal("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", stateRepo.Current.PreviousPowerSchemeGuid);
    }

    [Fact]
    public async Task CascadeCheck_RecoveryFromOutage_RestoresPreviousPowerScheme()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 3, RecoveryCanariesRequired = 2, FastConfirmDelaySeconds = 0 });
        var stateRepo = new InMemoryStateRepo
        {
            Current = new PersistedMonitorState(MonitorState.Outage, DateTimeOffset.UtcNow.AddMinutes(-15), null, null, null, "Outage", "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")
        };
        var probe = new FakeProbe(_ => true);
        var notifier = new SpyNotifier();
        var power = new SpyPowerPolicyManager();
        var svc = new CascadeCheckService(
            new InMemoryDeviceRepo(SeedDevices(5)),
            stateRepo,
            new InMemoryEventRepo(),
            new CanaryQueueSelector(opts),
            probe,
            new FakeGateway(true),
            new OutageStateMachine(opts),
            notifier,
            power,
            new FakeClock(DateTimeOffset.UtcNow),
            opts,
            NullLogger<CascadeCheckService>.Instance);

        var outcome = await svc.RunCascadeCheckAsync(CancellationToken.None);

        Assert.Equal(MonitorState.Online, outcome.CurrentState);
        Assert.Single(notifier.Sent);
        Assert.Equal(NotificationKind.PowerRecovered, notifier.Sent[0].Kind);
        Assert.Equal(1, power.RestoreCalls);
        Assert.Equal("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", power.LastRestoredGuid);
        Assert.Null(stateRepo.Current.PreviousPowerSchemeGuid);
    }

    [Fact]
    public async Task CascadeCheck_GatewayDownDuringOutage_StaysInOutage_AndRecoversWithAlertWhenCanariesReturn()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 3, RecoveryCanariesRequired = 2, FastConfirmDelaySeconds = 0 });
        var stateRepo = new InMemoryStateRepo
        {
            Current = new PersistedMonitorState(
                MonitorState.Outage,
                DateTimeOffset.UtcNow.AddMinutes(-57),
                null, null, null, "Outage",
                "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")
        };
        var notifier = new SpyNotifier();
        var power = new SpyPowerPolicyManager();
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var devices = new InMemoryDeviceRepo(SeedDevices(5));

        // Step 1: Router/UPS dies during outage -> stays Outage
        var svcRouterDown = new CascadeCheckService(
            devices, stateRepo, new InMemoryEventRepo(), new CanaryQueueSelector(opts),
            new FakeProbe(_ => false), new FakeGateway(false), new OutageStateMachine(opts),
            notifier, power, clock, opts, NullLogger<CascadeCheckService>.Instance);

        var outcomeDown = await svcRouterDown.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Equal(MonitorState.Outage, outcomeDown.CurrentState);
        Assert.NotNull(stateRepo.Current.OutageStartedUtc);
        Assert.Empty(notifier.Sent);

        // Step 2: Power and router return -> fires PowerRecovered and restores scheme
        clock.UtcNow = clock.UtcNow.AddMinutes(30);
        var svcRecovered = new CascadeCheckService(
            devices, stateRepo, new InMemoryEventRepo(), new CanaryQueueSelector(opts),
            new FakeProbe(_ => true), new FakeGateway(true), new OutageStateMachine(opts),
            notifier, power, clock, opts, NullLogger<CascadeCheckService>.Instance);

        var outcomeUp = await svcRecovered.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Equal(MonitorState.Online, outcomeUp.CurrentState);
        Assert.Single(notifier.Sent);
        Assert.Equal(NotificationKind.PowerRecovered, notifier.Sent[0].Kind);
        Assert.Equal(1, power.RestoreCalls);
        Assert.Null(stateRepo.Current.OutageStartedUtc);
    }

    [Fact]
    public async Task CascadeCheck_OutageUnacknowledged_SendsPushEvery2MinAndEmailEvery7Min()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions
        {
            FailureThresholdK = 3,
            MinimumCanariesForOutage = 2,
            FastConfirmDelaySeconds = 0,
            OutagePushReminderMinutes = 2,
            OutageEmailReminderMinutes = 7
        });
        var t0 = DateTimeOffset.UtcNow;
        var clock = new FakeClock(t0);
        var stateRepo = new InMemoryStateRepo();
        var notifier = new SpyNotifier();
        var svc = new CascadeCheckService(
            new InMemoryDeviceRepo(SeedDevices(5)), stateRepo, new InMemoryEventRepo(), new CanaryQueueSelector(opts),
            new FakeProbe(_ => false), new FakeGateway(true), new OutageStateMachine(opts),
            notifier, new SpyPowerPolicyManager(), clock, opts, NullLogger<CascadeCheckService>.Instance);

        // t=0: Initial outage alert (all channels)
        await svc.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Single(notifier.Sent);
        Assert.Equal(NotificationKind.OutageDetected, notifier.Sent[0].Kind);

        // t=1m: No reminder yet
        clock.UtcNow = t0.AddMinutes(1);
        await svc.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Single(notifier.Sent);

        // t=2m: WebPush reminder #2
        clock.UtcNow = t0.AddMinutes(2);
        await svc.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Equal(2, notifier.Sent.Count);
        Assert.Equal("WebPush", notifier.Sent[1].TargetChannel);
        Assert.Equal(2, notifier.Sent[1].AlertSequence);

        // t=7m: Both WebPush (#3) and SMTP (#2) reminders
        clock.UtcNow = t0.AddMinutes(7);
        await svc.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Equal(4, notifier.Sent.Count);
        Assert.Contains(notifier.Sent.Skip(2), m => m.TargetChannel == "WebPush" && m.AlertSequence == 3);
        Assert.Contains(notifier.Sent.Skip(2), m => m.TargetChannel == "SMTP" && m.AlertSequence == 2);
    }

    [Fact]
    public async Task CascadeCheck_OutageAcknowledged_StopsReminders_ButStillSendsRecoveryAlert()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions
        {
            FailureThresholdK = 3,
            RecoveryCanariesRequired = 2,
            FastConfirmDelaySeconds = 0,
            OutagePushReminderMinutes = 2,
            OutageEmailReminderMinutes = 7
        });
        var t0 = DateTimeOffset.UtcNow;
        var clock = new FakeClock(t0);
        var stateRepo = new InMemoryStateRepo
        {
            Current = new PersistedMonitorState(
                MonitorState.Outage, t0.AddMinutes(-10), null, null, null, "Outage",
                OutageAcknowledgedUtc: t0.AddMinutes(-5),
                OutageAcknowledgedBy: "App Móvil",
                LastPushAlertUtc: t0.AddMinutes(-10),
                LastEmailAlertUtc: t0.AddMinutes(-10),
                PushAlertCount: 1,
                EmailAlertCount: 1)
        };
        var notifier = new SpyNotifier();
        var devices = new InMemoryDeviceRepo(SeedDevices(5));

        var svcDown = new CascadeCheckService(
            devices, stateRepo, new InMemoryEventRepo(), new CanaryQueueSelector(opts),
            new FakeProbe(_ => false), new FakeGateway(true), new OutageStateMachine(opts),
            notifier, new SpyPowerPolicyManager(), clock, opts, NullLogger<CascadeCheckService>.Instance);

        await svcDown.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Empty(notifier.Sent);

        // Power returns -> still notifies recovery!
        var svcUp = new CascadeCheckService(
            devices, stateRepo, new InMemoryEventRepo(), new CanaryQueueSelector(opts),
            new FakeProbe(_ => true), new FakeGateway(true), new OutageStateMachine(opts),
            notifier, new SpyPowerPolicyManager(), clock, opts, NullLogger<CascadeCheckService>.Instance);

        var outcome = await svcUp.RunCascadeCheckAsync(CancellationToken.None);
        Assert.Equal(MonitorState.Online, outcome.CurrentState);
        Assert.Single(notifier.Sent);
        Assert.Equal(NotificationKind.PowerRecovered, notifier.Sent[0].Kind);
    }

    [Fact]
    public async Task CascadeCheck_WhenOnlineButStuckInPowerSaver_AutoRestoresNormalPowerScheme()
    {
        var opts = new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions
        {
            FailureThresholdK = 3,
            RecoveryCanariesRequired = 2,
            FastConfirmDelaySeconds = 0,
            PowerSaverSchemeGuid = "a1841308-3541-4fab-bc81-f71556f20b4a",
            DefaultNormalSchemeGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"
        });
        var stateRepo = new InMemoryStateRepo
        {
            Current = new PersistedMonitorState(
                MonitorState.NetworkDown,
                DateTimeOffset.UtcNow.AddMinutes(-30),
                null, null, null, "NetworkDown",
                PreviousPowerSchemeGuid: "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")
        };
        var power = new SpyPowerPolicyManager
        {
            ActiveSchemeGuid = "a1841308-3541-4fab-bc81-f71556f20b4a"
        };
        var eventRepo = new InMemoryEventRepo();
        var svc = new CascadeCheckService(
            new InMemoryDeviceRepo(SeedDevices(5)),
            stateRepo,
            eventRepo,
            new CanaryQueueSelector(opts),
            new FakeProbe(_ => true),
            new FakeGateway(true),
            new OutageStateMachine(opts),
            new SpyNotifier(),
            power,
            new FakeClock(DateTimeOffset.UtcNow),
            opts,
            NullLogger<CascadeCheckService>.Instance);

        var outcome = await svc.RunCascadeCheckAsync(CancellationToken.None);

        Assert.Equal(MonitorState.Online, outcome.CurrentState);
        Assert.Equal(1, power.RestoreCalls);
        Assert.Equal("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", power.ActiveSchemeGuid);
        Assert.Null(stateRepo.Current.OutageStartedUtc);
        Assert.Null(stateRepo.Current.PreviousPowerSchemeGuid);
        Assert.Contains(eventRepo.Events, e => e.EventType == "POWER_POLICY");
    }
}
