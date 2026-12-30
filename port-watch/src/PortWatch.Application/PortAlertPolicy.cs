using Microsoft.Extensions.Options;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class PortAlertPolicy : IPortAlertPolicy
{
    private readonly IOptionsMonitor<PortWatchOptions> _options;

    public PortAlertPolicy(IOptionsMonitor<PortWatchOptions> options)
    {
        _options = options;
    }

    public AlertSeverity Classify(PortChange change)
    {
        var opts = _options.CurrentValue;
        var sensitive = opts.SensitivePorts.Contains(change.LocalPort);
        var expected = opts.ExpectedPorts.Contains(change.LocalPort);

        return change.Kind switch
        {
            PortChangeKind.ListenerOpened when sensitive => AlertSeverity.Critical,
            PortChangeKind.ListenerOpened => AlertSeverity.Warning,
            PortChangeKind.ListenerClosed when expected || sensitive => AlertSeverity.Warning,
            PortChangeKind.ConnectionOpened when sensitive && IsPublicRemote(change.RemoteAddress) => AlertSeverity.Critical,
            PortChangeKind.ConnectionOpened when sensitive => AlertSeverity.Warning,
            PortChangeKind.ConnectionOpened => AlertSeverity.Info,
            _ => AlertSeverity.Info
        };
    }

    public bool ShouldNotify(PortChange change, AlertSeverity severity)
    {
        if (change.Kind == PortChangeKind.ConnectionClosed)
        {
            return false;
        }

        return severity is AlertSeverity.Warning or AlertSeverity.Critical;
    }

    internal static bool IsPublicRemote(string? address) => IpAddressClassifier.IsPublic(address);
}
