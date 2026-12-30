using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Infrastructure.Network;

/// <summary>
/// Composite probe (OCP/LSP): tries ICMP first, and if unreachable and a TCP port is known, falls back to TCP.
/// </summary>
public sealed class HybridCanaryProbe : ICanaryProbe
{
    private readonly IcmpCanaryProbe _icmpProbe;
    private readonly TcpCanaryProbe _tcpProbe;

    public HybridCanaryProbe(IcmpCanaryProbe icmpProbe, TcpCanaryProbe tcpProbe)
    {
        _icmpProbe = icmpProbe;
        _tcpProbe = tcpProbe;
    }

    public string ProtocolName => "HYBRID";

    public async Task<ProbeResult> ProbeAsync(string ipAddress, int? tcpPort, int timeoutMs, CancellationToken cancellationToken)
    {
        var icmpResult = await _icmpProbe.ProbeAsync(ipAddress, null, timeoutMs, cancellationToken);
        if (icmpResult.IsUp)
        {
            return icmpResult;
        }

        if (tcpPort is > 0)
        {
            var tcpResult = await _tcpProbe.ProbeAsync(ipAddress, tcpPort, timeoutMs, cancellationToken);
            if (tcpResult.IsUp)
            {
                return tcpResult;
            }

            return new ProbeResult(ipAddress, false, ProtocolName, null, $"{icmpResult.Detail} | {tcpResult.Detail}");
        }

        return icmpResult;
    }
}
