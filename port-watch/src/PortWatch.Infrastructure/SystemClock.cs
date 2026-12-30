using PortWatch.Domain.Abstractions;

namespace PortWatch.Infrastructure;

public sealed class SystemClock : ISystemClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
