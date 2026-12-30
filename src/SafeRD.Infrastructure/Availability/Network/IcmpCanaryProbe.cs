using System.Net.NetworkInformation;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Infrastructure.Network;

public sealed class IcmpCanaryProbe : ICanaryProbe
{
    public string ProtocolName => "ICMP";

    public async Task<ProbeResult> ProbeAsync(string ipAddress, int? tcpPort, int timeoutMs, CancellationToken cancellationToken)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(ipAddress, timeoutMs).WaitAsync(cancellationToken);

            if (reply.Status == IPStatus.Success)
            {
                return new ProbeResult(ipAddress, true, ProtocolName, reply.RoundtripTime, $"ICMP:{reply.RoundtripTime}ms");
            }

            return new ProbeResult(ipAddress, false, ProtocolName, null, $"ICMP:{reply.Status}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ProbeResult(ipAddress, false, ProtocolName, null, $"ICMP:Error({ex.GetType().Name})");
        }
    }
}
