namespace DetectorIot.Service.Domain.Abstractions;

public interface ISystemClock
{
    DateTimeOffset UtcNow { get; }
    DateTimeOffset LocalNow { get; }
}
