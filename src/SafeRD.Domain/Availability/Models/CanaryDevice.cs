namespace DetectorIot.Service.Domain.Models;

public sealed class CanaryDevice
{
    /// <summary>Primary identity (normalized MAC address AA-BB-CC-DD-EE-FF, or IP fallback if MAC unavailable).</summary>
    public required string Id { get; init; }

    public required string IpAddress { get; set; }
    public string? MacAddress { get; set; }
    public string? Hostname { get; set; }
    public int? PreferredTcpPort { get; set; }
    public CanaryStatus Status { get; set; } = CanaryStatus.Active;
    public string? ExclusionReason { get; set; }

    /// <summary>Reliability score from 0.0 to 100.0 used to prioritize the ping queue.</summary>
    public double ReliabilityScore { get; set; } = 50.0;

    public int TotalProbes { get; set; }
    public int SuccessfulProbes { get; set; }
    public int ConsecutiveFailures { get; set; }
    public bool LastProbeUp { get; set; } = true;
    public long? LastRttMs { get; set; }
    public string? LastProbeDetail { get; set; }

    public DateTimeOffset FirstSeenUtc { get; init; }
    public DateTimeOffset LastSeenUtc { get; set; }
    public DateTimeOffset? LastCheckedUtc { get; set; }

    public double UptimePercent => TotalProbes == 0 ? 100.0 : Math.Round((double)SuccessfulProbes / TotalProbes * 100.0, 1);
}
