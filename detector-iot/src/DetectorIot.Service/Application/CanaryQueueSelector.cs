using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class CanaryQueueSelector : ICanaryQueueSelector
{
    private readonly IOptionsMonitor<MonitorOptions> _options;

    public CanaryQueueSelector(IOptionsMonitor<MonitorOptions> options)
    {
        _options = options;
    }

    public IReadOnlyList<CanaryDevice> BuildPriorityQueue(IEnumerable<CanaryDevice> allDevices)
    {
        return allDevices
            .Where(d => d.Status == CanaryStatus.Active)
            .OrderByDescending(d => d.ReliabilityScore)
            .ThenBy(d => d.ConsecutiveFailures)
            .ThenByDescending(d => d.LastSeenUtc)
            .ThenBy(d => d.IpAddress, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public int ComputeEffectiveThreshold(int queueSize)
    {
        if (queueSize <= 0)
            return 0;

        var configuredK = Math.Max(1, _options.CurrentValue.FailureThresholdK);
        return Math.Min(configuredK, queueSize);
    }

    public void RecordProbeSuccess(CanaryDevice device, ProbeResult result, DateTimeOffset timestampUtc)
    {
        device.TotalProbes++;
        device.SuccessfulProbes++;
        device.ConsecutiveFailures = 0;
        device.LastProbeUp = true;
        device.LastRttMs = result.RttMs;
        device.LastProbeDetail = result.Detail;
        device.LastSeenUtc = timestampUtc;
        device.LastCheckedUtc = timestampUtc;
        device.ReliabilityScore = Math.Min(100.0, Math.Round(device.ReliabilityScore + 3.0, 2));
    }

    public void RecordProbeFailure(CanaryDevice device, ProbeResult result, DateTimeOffset timestampUtc)
    {
        device.TotalProbes++;
        device.ConsecutiveFailures++;
        device.LastProbeUp = false;
        device.LastRttMs = null;
        device.LastProbeDetail = result.Detail;
        device.LastCheckedUtc = timestampUtc;
        device.ReliabilityScore = Math.Max(0.0, Math.Round(device.ReliabilityScore - 15.0, 2));
    }
}
