using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Tests;

public sealed class BanServiceTests
{
    [Fact]
    public async Task FifthPublicFailure_BansIp()
    {
        var repo = new MemoryBanRepository { Cursor = 1 };
        var firewall = new MemoryFirewall();
        var reader = new MemoryLogonReader();
        for (var i = 0; i < 5; i++)
        {
            reader.Attempts.Add(new FailedLogonAttempt(10 + i, DateTimeOffset.UtcNow, "203.0.113.10", "admin", "3"));
        }

        var service = Create(repo, firewall, reader);
        await service.ProcessFailedLogonsAsync(CancellationToken.None);

        Assert.Contains("203.0.113.10", firewall.Banned);
        Assert.Single(await service.GetActiveBansAsync(CancellationToken.None));
    }

    [Fact]
    public async Task FirstRun_DoesNotBanHistoricalFailures()
    {
        var repo = new MemoryBanRepository { Cursor = 0 };
        var firewall = new MemoryFirewall();
        var reader = new MemoryLogonReader();
        reader.Attempts.Add(new FailedLogonAttempt(99, DateTimeOffset.UtcNow, "203.0.113.10", "admin", "3"));

        var service = Create(repo, firewall, reader);
        await service.ProcessFailedLogonsAsync(CancellationToken.None);

        Assert.Empty(firewall.Banned);
        Assert.Equal(99, repo.Cursor);
    }

    private static BanService Create(MemoryBanRepository repo, MemoryFirewall firewall, MemoryLogonReader reader)
    {
        var options = new StaticOptions(new PortWatchOptions());
        return new BanService(
            reader,
            repo,
            firewall,
            new BanDecisionPolicy(options),
            new FixedClock(),
            options,
            NullLogger<BanService>.Instance);
    }

    private sealed class FixedClock : ISystemClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class StaticOptions : IOptionsMonitor<PortWatchOptions>
    {
        public StaticOptions(PortWatchOptions value) => CurrentValue = value;
        public PortWatchOptions CurrentValue { get; }
        public PortWatchOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<PortWatchOptions, string?> listener) => null;
    }

    private sealed class MemoryLogonReader : IFailedLogonReader
    {
        public List<FailedLogonAttempt> Attempts { get; } = [];
        public IReadOnlyList<FailedLogonAttempt> ReadAfter(long lastRecordId, int maxEvents) =>
            Attempts.Where(a => a.RecordId > lastRecordId).Take(maxEvents).ToList();
    }

    private sealed class MemoryFirewall : IFirewallBanEnforcer
    {
        public HashSet<string> Banned { get; } = new(StringComparer.OrdinalIgnoreCase);
        public void Ban(string ipAddress) => Banned.Add(ipAddress);
        public void Unban(string ipAddress) => Banned.Remove(ipAddress);
    }

    private sealed class MemoryBanRepository : IBanRepository
    {
        public long Cursor { get; set; }
        private readonly List<FailedLogonAttempt> _failures = [];
        private readonly Dictionary<string, FirewallBan> _bans = new(StringComparer.OrdinalIgnoreCase);

        public Task<long> GetLogCursorAsync(CancellationToken cancellationToken) => Task.FromResult(Cursor);
        public Task SaveLogCursorAsync(long recordId, CancellationToken cancellationToken)
        {
            Cursor = recordId;
            return Task.CompletedTask;
        }

        public Task<int> CountRecentFailuresAsync(string ipAddress, DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
            Task.FromResult(_failures.Count(f => f.IpAddress == ipAddress && f.TimestampUtc >= sinceUtc));

        public Task AddFailureAsync(FailedLogonAttempt attempt, CancellationToken cancellationToken)
        {
            _failures.Add(attempt);
            return Task.CompletedTask;
        }

        public Task UpsertBanAsync(FirewallBan ban, CancellationToken cancellationToken)
        {
            _bans[ban.IpAddress] = ban;
            return Task.CompletedTask;
        }

        public Task<FirewallBan?> GetBanAsync(string ipAddress, CancellationToken cancellationToken) =>
            Task.FromResult(_bans.TryGetValue(ipAddress, out var ban) ? ban : null);

        public Task<IReadOnlyList<FirewallBan>> GetActiveBansAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FirewallBan>>(_bans.Values.Where(b => b.ExpiresAtUtc > utcNow).ToList());

        public Task<IReadOnlyList<FirewallBan>> GetExpiredBansAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FirewallBan>>(_bans.Values.Where(b => b.ExpiresAtUtc <= utcNow).ToList());

        public Task RemoveBanAsync(string ipAddress, CancellationToken cancellationToken)
        {
            _bans.Remove(ipAddress);
            return Task.CompletedTask;
        }
    }
}
