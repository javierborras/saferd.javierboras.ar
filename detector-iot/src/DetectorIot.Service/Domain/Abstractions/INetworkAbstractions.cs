using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Domain.Abstractions;

public interface ICanaryProbe
{
    string ProtocolName { get; }
    Task<ProbeResult> ProbeAsync(string ipAddress, int? tcpPort, int timeoutMs, CancellationToken cancellationToken);
}

public interface IGatewayGuard
{
    Task<(bool IsReachable, string? GatewayIp, string Detail)> CheckGatewayAsync(CancellationToken cancellationToken);
}

public interface ILanScanner
{
    Task<(string SubnetScanned, IReadOnlyList<DiscoveredHost> Hosts)> ScanAsync(CancellationToken cancellationToken);
}
