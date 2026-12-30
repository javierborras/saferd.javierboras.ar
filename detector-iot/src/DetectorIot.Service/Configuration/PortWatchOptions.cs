namespace DetectorIot.Service.Configuration;

public sealed class PortWatchOptions
{
    public const string SectionName = "PortWatch";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "http://127.0.0.1:5056";
    public int TimeoutSeconds { get; set; } = 4;
}
