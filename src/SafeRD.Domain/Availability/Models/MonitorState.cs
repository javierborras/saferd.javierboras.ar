namespace DetectorIot.Service.Domain.Models;

public enum MonitorState
{
    Online = 0,
    Suspect = 1,
    Outage = 2,
    Recovering = 3,
    NetworkDown = 4
}

public enum CanaryStatus
{
    Active = 0,
    Excluded = 1
}

public enum NotificationKind
{
    OutageDetected,
    OutageReminder,
    PowerRecovered,
    DailyHealthReport,
    Test,
    PortWatchAlert
}
