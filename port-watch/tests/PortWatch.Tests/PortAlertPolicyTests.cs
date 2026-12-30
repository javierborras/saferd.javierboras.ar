using Microsoft.Extensions.Options;
using PortWatch.Application;
using PortWatch.Domain.Models;

namespace PortWatch.Tests;

public sealed class PortAlertPolicyTests
{
    private readonly PortAlertPolicy _policy = new(new StaticOptions(new PortWatchOptions()));

    [Fact]
    public void PublicRdpConnection_IsCritical()
    {
        var change = Connection("203.0.113.10", 3389);
        var severity = _policy.Classify(change);
        Assert.Equal(AlertSeverity.Critical, severity);
        Assert.True(_policy.ShouldNotify(change, severity));
    }

    [Fact]
    public void LanRdpConnection_IsWarning()
    {
        var change = Connection("192.168.68.20", 3389);
        Assert.Equal(AlertSeverity.Warning, _policy.Classify(change));
    }

    [Fact]
    public void ClosedConnection_DoesNotNotify()
    {
        var change = Connection("192.168.68.20", 3389) with { Kind = PortChangeKind.ConnectionClosed };
        var severity = _policy.Classify(change);
        Assert.False(_policy.ShouldNotify(change, severity));
    }

    [Fact]
    public void ExpectedPortClosed_IsWarning()
    {
        var change = new PortChange(
            PortChangeKind.ListenerClosed,
            PortProtocol.Tcp,
            443,
            "0.0.0.0",
            null,
            null,
            4,
            "System",
            "Se cerró 443");

        Assert.Equal(AlertSeverity.Warning, _policy.Classify(change));
    }

    private static PortChange Connection(string remote, int port) =>
        new(
            PortChangeKind.ConnectionOpened,
            PortProtocol.Tcp,
            port,
            "0.0.0.0",
            remote,
            51234,
            100,
            "TermService",
            "conexion");

    private sealed class StaticOptions : IOptionsMonitor<PortWatchOptions>
    {
        public StaticOptions(PortWatchOptions value) => CurrentValue = value;
        public PortWatchOptions CurrentValue { get; }
        public PortWatchOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<PortWatchOptions, string?> listener) => null;
    }
}
