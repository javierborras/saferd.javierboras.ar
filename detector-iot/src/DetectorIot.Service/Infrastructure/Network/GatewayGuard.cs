using System.Net.NetworkInformation;
using System.Net.Sockets;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Network;

public sealed class GatewayGuard : IGatewayGuard
{
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ICanaryProbe _probe;

    public GatewayGuard(IOptionsMonitor<MonitorOptions> options, ICanaryProbe probe)
    {
        _options = options;
        _probe = probe;
    }

    public async Task<(bool IsReachable, string? GatewayIp, string Detail)> CheckGatewayAsync(CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        var gatewayIp = !string.IsNullOrWhiteSpace(opts.GatewayIp)
            ? opts.GatewayIp.Trim()
            : DetectDefaultGatewayIp();

        if (string.IsNullOrWhiteSpace(gatewayIp))
        {
            return (false, null, "No se detectó gateway IPv4 activo en la interfaz de red");
        }

        var result = await _probe.ProbeAsync(gatewayIp, 80, opts.ProbeTimeoutMs, cancellationToken);
        return (result.IsUp, gatewayIp, result.Detail);
    }

    public static string? DetectDefaultGatewayIp()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;

            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var props = nic.GetIPProperties();
            var gw = props.GatewayAddresses
                .Select(g => g.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any));

            if (gw is not null)
            {
                return gw.ToString();
            }
        }

        return null;
    }
}
