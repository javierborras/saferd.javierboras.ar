using System.Diagnostics;
using System.Net.Sockets;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Infrastructure.Network;

public sealed class TcpCanaryProbe : ICanaryProbe
{
    public string ProtocolName => "TCP";

    public async Task<ProbeResult> ProbeAsync(string ipAddress, int? tcpPort, int timeoutMs, CancellationToken cancellationToken)
    {
        if (tcpPort is null or <= 0)
        {
            return new ProbeResult(ipAddress, false, ProtocolName, null, "TCP:NoPort");
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutMs);

            await client.ConnectAsync(ipAddress, tcpPort.Value, timeoutCts.Token);
            sw.Stop();

            return new ProbeResult(ipAddress, true, ProtocolName, sw.ElapsedMilliseconds, $"TCP:{tcpPort.Value}({sw.ElapsedMilliseconds}ms)");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ProbeResult(ipAddress, false, ProtocolName, null, $"TCP:{tcpPort.Value}:Timeout");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SocketException ex)
        {
            return new ProbeResult(ipAddress, false, ProtocolName, null, $"TCP:{tcpPort.Value}:{ex.SocketErrorCode}");
        }
        catch (Exception ex)
        {
            return new ProbeResult(ipAddress, false, ProtocolName, null, $"TCP:{tcpPort.Value}:{ex.GetType().Name}");
        }
    }
}
