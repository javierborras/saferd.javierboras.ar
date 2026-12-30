using Microsoft.Extensions.Options;
using PortWatch.Application;
using PortWatch.Domain.Models;

namespace PortWatch.Tests;

public sealed class BanDecisionPolicyTests
{
    private readonly BanDecisionPolicy _policy = new(new StaticOptions(new PortWatchOptions()));

    [Fact]
    public void PublicRdpFailure_IsConsidered()
    {
        var attempt = Attempt("203.0.113.10", "3");
        Assert.True(_policy.ShouldConsider(attempt));
    }

    [Fact]
    public void LanFailure_IsIgnored()
    {
        Assert.False(_policy.ShouldConsider(Attempt("192.168.68.20", "10")));
    }

    [Fact]
    public void InteractiveLocalFailure_IsIgnored()
    {
        Assert.False(_policy.ShouldConsider(Attempt("203.0.113.10", "2")));
    }

    [Fact]
    public void Threshold_RequiresConfiguredFailures()
    {
        Assert.False(_policy.ShouldBan(4));
        Assert.True(_policy.ShouldBan(5));
    }

    private static FailedLogonAttempt Attempt(string ip, string logonType) =>
        new(10, DateTimeOffset.UtcNow, ip, "admin", logonType);

    private sealed class StaticOptions : IOptionsMonitor<PortWatchOptions>
    {
        public StaticOptions(PortWatchOptions value) => CurrentValue = value;
        public PortWatchOptions CurrentValue { get; }
        public PortWatchOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<PortWatchOptions, string?> listener) => null;
    }
}
