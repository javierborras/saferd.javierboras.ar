namespace DetectorIot.CloudWatchdog.Configuration;

public sealed class WatchdogOptions
{
    public const string SectionName = "Watchdog";

    public string UserApiToken { get; set; } = "";
    public string SharedSecret { get; set; } = "";
    public int DeadManThresholdSeconds { get; set; } = 180;
    public int PushReminderMinutes { get; set; } = 2;
    public int EmailReminderMinutes { get; set; } = 7;
    public int EvaluationIntervalSeconds { get; set; } = 30;
    public int KeepAliveIntervalMinutes { get; set; } = 4;
    public string PublicSelfUrl { get; set; } = "https://erikata.runasp.net";
    public string StateFilePath { get; set; } = "App_Data/watchdog-state.json";
}

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public bool Enabled { get; set; } = false;
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public int TimeoutMs { get; set; } = 30000;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string ToAddress { get; set; } = "";

    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(Host) &&
        !string.IsNullOrWhiteSpace(Username) &&
        !string.IsNullOrWhiteSpace(Password) &&
        !string.IsNullOrWhiteSpace(FromAddress) &&
        !string.IsNullOrWhiteSpace(ToAddress);
}
