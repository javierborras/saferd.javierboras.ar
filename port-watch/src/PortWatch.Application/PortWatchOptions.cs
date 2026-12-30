namespace PortWatch.Application;

public sealed class PortWatchOptions
{
    public const string SectionName = "PortWatch";

    public string ListenUrl { get; set; } = "http://127.0.0.1:5056";
    public string DatabasePath { get; set; } = "data/port-watch.db";
    public int ScanIntervalSeconds { get; set; } = 15;
    public int[] ExpectedPorts { get; set; } = [80, 443, 3389, 5055];
    public int[] SensitivePorts { get; set; } = [3389, 445, 5985, 5986, 22];
    public int[] WatchedConnectionPorts { get; set; } = [3389, 445, 5985, 5986];
    public bool NotifyDetectorIot { get; set; } = true;
    public string DetectorIotBaseUrl { get; set; } = "http://127.0.0.1:5055";
    public bool AutoBanEnabled { get; set; } = true;
    public int[] PublishedBanPorts { get; set; } = [3389];
    public int FailedLogonsBeforeBan { get; set; } = 5;
    public int FailedLogonWindowMinutes { get; set; } = 15;
    public int BanDurationHours { get; set; } = 24;
    public string[] WhitelistedIps { get; set; } = [];
    public string RescueUnbanFile { get; set; } = @"C:\ProgramData\PortWatch\unban.txt";
}
