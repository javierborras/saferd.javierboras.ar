namespace DetectorIot.Service.Configuration;

public sealed class MonitorOptions
{
    public const string SectionName = "Monitor";

    /// <summary>Base URL where the embedded dashboard and API listen.</summary>
    public string ListenUrl { get; set; } = "http://127.0.0.1:5055";

    /// <summary>SQLite database path (relative to app base directory or absolute).</summary>
    public string DatabasePath { get; set; } = "data/detector-iot.db";

    /// <summary>LAN discovery interval in hours (only runs while Online).</summary>
    public int ScanIntervalHours { get; set; } = 2;

    /// <summary>Cascade canary check interval in minutes while Online.</summary>
    public int CheckIntervalMinutes { get; set; } = 10;

    /// <summary>Faster check interval in seconds while in Outage/Recovering state.</summary>
    public int OutageCheckIntervalSeconds { get; set; } = 30;

    /// <summary>Minutes between repeating WebPush alerts while an outage is active and unacknowledged.</summary>
    public int OutagePushReminderMinutes { get; set; } = 2;

    /// <summary>Minutes between repeating SMTP email alerts while an outage is active and unacknowledged.</summary>
    public int OutageEmailReminderMinutes { get; set; } = 7;

    /// <summary>Maximum consecutive canary failures in the queue before suspecting an outage (K).</summary>
    public int FailureThresholdK { get; set; } = 5;

    /// <summary>Minimum number of active canaries required to declare a confirmed outage.</summary>
    public int MinimumCanariesForOutage { get; set; } = 2;

    /// <summary>Seconds to wait before doing the rapid re-verification pass after K failures.</summary>
    public int FastConfirmDelaySeconds { get; set; } = 30;

    /// <summary>Number of canaries that must respond UP to confirm power recovery.</summary>
    public int RecoveryCanariesRequired { get; set; } = 2;

    /// <summary>Individual probe timeout in milliseconds.</summary>
    public int ProbeTimeoutMs { get; set; } = 1500;

    /// <summary>Optional explicit gateway IP (e.g. 192.168.68.1). If empty, auto-detected from active NIC.</summary>
    public string? GatewayIp { get; set; }

    /// <summary>Optional subnet CIDR to scan (e.g. 192.168.68.0/24). If empty, derived from local IPv4 (/24).</summary>
    public string? SubnetCidr { get; set; }

    /// <summary>Maximum concurrent probes during LAN discovery scan.</summary>
    public int ScanMaxConcurrency { get; set; } = 64;

    /// <summary>Hour of day (0-23, local time) to send the daily health summary email.</summary>
    public int DailyReportHour { get; set; } = 9;

    /// <summary>Minute of hour (0-59, local time) to send the daily health summary email.</summary>
    public int DailyReportMinute { get; set; } = 0;

    /// <summary>Hostnames (substring, case-insensitive) automatically marked as Excluded (notebooks, phones, etc.).</summary>
    public List<string> AutoExcludeHostnamePatterns { get; set; } =
    [
        "iphone", "ipad", "galaxy", "pixel", "android", "macbook", "laptop", "notebook", "nb"
    ];

    /// <summary>Explicit MAC addresses (AA-BB-CC-DD-EE-FF) to always exclude.</summary>
    public List<string> ExcludedMacs { get; set; } = [];

    /// <summary>Explicit IPs to always exclude (in addition to gateway and local host).</summary>
    public List<string> ExcludedIps { get; set; } = [];

    /// <summary>When true, automatically switches Windows to Power saver on confirmed outage and restores on recovery.</summary>
    public bool AutoPowerSaverOnOutage { get; set; } = true;

    /// <summary>Windows Power saver scheme GUID.</summary>
    public string PowerSaverSchemeGuid { get; set; } = "a1841308-3541-4fab-bc81-f71556f20b4a";

    /// <summary>Fallback normal scheme GUID to restore on recovery if previous scheme wasn't captured.</summary>
    public string? DefaultNormalSchemeGuid { get; set; } = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    /// <summary>Optional fixed API token for remote mobile/tunnel access. If empty, auto-generated and stored in SQLite.</summary>
    public string? RemoteApiToken { get; set; }

    /// <summary>Public HTTPS base URL (e.g. Cloudflare Tunnel host) used to build the mobile pairing link.</summary>
    public string PublicBaseUrl { get; set; } = "https://iot.javierborras.ar";
}
