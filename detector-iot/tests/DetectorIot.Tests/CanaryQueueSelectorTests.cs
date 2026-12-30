using DetectorIot.Service.Application;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Tests;

internal sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue => value;
    public T Get(string? name) => value;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

public sealed class CanaryQueueSelectorTests
{
    [Fact]
    public void BuildPriorityQueue_OrdersActiveDevicesByReliabilityAndExcludesExcluded()
    {
        var selector = new CanaryQueueSelector(new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 5 }));
        var now = DateTimeOffset.UtcNow;

        var devices = new[]
        {
            new CanaryDevice { Id = "A", IpAddress = "192.168.68.10", Status = CanaryStatus.Active, ReliabilityScore = 50, FirstSeenUtc = now, LastSeenUtc = now },
            new CanaryDevice { Id = "B", IpAddress = "192.168.68.11", Status = CanaryStatus.Excluded, ReliabilityScore = 100, FirstSeenUtc = now, LastSeenUtc = now },
            new CanaryDevice { Id = "C", IpAddress = "192.168.68.12", Status = CanaryStatus.Active, ReliabilityScore = 95, FirstSeenUtc = now, LastSeenUtc = now },
            new CanaryDevice { Id = "D", IpAddress = "192.168.68.13", Status = CanaryStatus.Active, ReliabilityScore = 75, FirstSeenUtc = now, LastSeenUtc = now }
        };

        var queue = selector.BuildPriorityQueue(devices);

        Assert.Equal(3, queue.Count);
        Assert.Equal(["C", "D", "A"], queue.Select(x => x.Id).ToArray());
    }

    [Fact]
    public void ComputeEffectiveThreshold_CapsAtQueueSize()
    {
        var selector = new CanaryQueueSelector(new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions { FailureThresholdK = 5 }));

        Assert.Equal(0, selector.ComputeEffectiveThreshold(0));
        Assert.Equal(3, selector.ComputeEffectiveThreshold(3));
        Assert.Equal(5, selector.ComputeEffectiveThreshold(10));
    }

    [Fact]
    public void RecordProbeFailure_LowersScoreAndIncrementsConsecutiveFailures()
    {
        var selector = new CanaryQueueSelector(new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions()));
        var now = DateTimeOffset.UtcNow;
        var dev = new CanaryDevice { Id = "A", IpAddress = "192.168.68.10", ReliabilityScore = 60, FirstSeenUtc = now, LastSeenUtc = now };

        selector.RecordProbeFailure(dev, new ProbeResult("192.168.68.10", false, "ICMP", null, "TimedOut"), now);

        Assert.Equal(45, dev.ReliabilityScore);
        Assert.Equal(1, dev.ConsecutiveFailures);
        Assert.False(dev.LastProbeUp);
    }
}
