namespace DetectorIot.Service.Configuration;

public sealed class CloudHeartbeatOptions
{
    public const string SectionName = "CloudHeartbeat";

    /// <summary>When true, sends periodic bidirectional heartbeats to the cloud watchdog (e.g. MonsterASP).</summary>
    public bool Enabled { get; set; } = false;

    /// <summary>Base HTTPS URL of the cloud watchdog app (e.g. https://erikata.runasp.net).</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>Shared secret sent in X-Heartbeat-Key header.</summary>
    public string SharedSecret { get; set; } = "";

    /// <summary>Heartbeat interval in seconds while Online/Normal.</summary>
    public int NormalIntervalSeconds { get; set; } = 60;

    /// <summary>Heartbeat interval in seconds while Outage/Recovering.</summary>
    public int OutageIntervalSeconds { get; set; } = 25;

    /// <summary>HTTP request timeout in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 10;
}
