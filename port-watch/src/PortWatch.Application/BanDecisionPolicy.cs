using Microsoft.Extensions.Options;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class BanDecisionPolicy
{
    private readonly IOptionsMonitor<PortWatchOptions> _options;

    public BanDecisionPolicy(IOptionsMonitor<PortWatchOptions> options)
    {
        _options = options;
    }

    public bool ShouldConsider(FailedLogonAttempt attempt)
    {
        var opts = _options.CurrentValue;
        if (!opts.AutoBanEnabled)
        {
            return false;
        }

        if (!IpAddressClassifier.TryNormalize(attempt.IpAddress, out var ip))
        {
            return false;
        }

        if (!IpAddressClassifier.IsPublic(ip))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(attempt.LogonType) &&
            attempt.LogonType is not ("3" or "10"))
        {
            return false;
        }

        return !opts.WhitelistedIps.Contains(ip, StringComparer.OrdinalIgnoreCase);
    }

    public bool ShouldBan(int failuresInWindow)
    {
        var threshold = Math.Max(1, _options.CurrentValue.FailedLogonsBeforeBan);
        return failuresInWindow >= threshold;
    }

    public DateTimeOffset ComputeExpiry(DateTimeOffset utcNow) =>
        utcNow.AddHours(Math.Max(1, _options.CurrentValue.BanDurationHours));

    public DateTimeOffset WindowStart(DateTimeOffset utcNow) =>
        utcNow.AddMinutes(-Math.Max(1, _options.CurrentValue.FailedLogonWindowMinutes));
}
