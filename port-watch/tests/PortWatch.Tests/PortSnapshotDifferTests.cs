using PortWatch.Application;
using PortWatch.Domain.Models;

namespace PortWatch.Tests;

public sealed class PortSnapshotDifferTests
{
    private readonly PortSnapshotDiffer _differ = new();

    [Fact]
    public void FirstSnapshot_DoesNotEmitChanges()
    {
        var current = Snapshot(Listener(80));
        var changes = _differ.Diff(null, current);
        Assert.Empty(changes);
    }

    [Fact]
    public void DetectsOpenedAndClosedListeners()
    {
        var previous = Snapshot(Listener(80), Listener(443));
        var current = Snapshot(Listener(80), Listener(3389));

        var changes = _differ.Diff(previous, current);

        Assert.Contains(changes, c => c.Kind == PortChangeKind.ListenerOpened && c.LocalPort == 3389);
        Assert.Contains(changes, c => c.Kind == PortChangeKind.ListenerClosed && c.LocalPort == 443);
        Assert.DoesNotContain(changes, c => c.LocalPort == 80);
    }

    [Fact]
    public void DetectsNewWatchedConnection()
    {
        var previous = Snapshot(Listener(3389));
        var current = new PortSnapshot(
            DateTimeOffset.UtcNow,
            [Listener(3389)],
            [Connection("192.168.68.20", 3389)]);

        var changes = _differ.Diff(previous, current);

        var opened = Assert.Single(changes);
        Assert.Equal(PortChangeKind.ConnectionOpened, opened.Kind);
        Assert.Equal("192.168.68.20", opened.RemoteAddress);
    }

    private static PortSnapshot Snapshot(params PortListener[] listeners) =>
        new(DateTimeOffset.UtcNow, listeners, []);

    private static PortListener Listener(int port) =>
        new(PortProtocol.Tcp, "0.0.0.0", port, 10, "test");

    private static PortConnection Connection(string remote, int localPort) =>
        new("0.0.0.0", localPort, remote, 50000, "Established", 10, "TermService");
}
