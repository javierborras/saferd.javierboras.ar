using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Network;

/// <summary>
/// Discovers active devices on the local LAN by sweeping IPv4 addresses and reading the OS ARP table.
/// </summary>
public sealed partial class ArpLanScanner : ILanScanner
{
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ILogger<ArpLanScanner> _logger;

    [GeneratedRegex(@"^\s*(\d{1,3}(?:\.\d{1,3}){3})\s+([0-9a-fA-F]{2}(?:-[0-9a-fA-F]{2}){5})\s+(\w+)", RegexOptions.Compiled)]
    private static partial Regex ArpLineRegex();

    public ArpLanScanner(IOptionsMonitor<MonitorOptions> options, ILogger<ArpLanScanner> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task<(string SubnetScanned, IReadOnlyList<DiscoveredHost> Hosts)> ScanAsync(CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        var (subnetLabel, ipsToScan, localIps, gatewayIp) = ResolveScanTargets(opts);

        if (ipsToScan.Count == 0)
        {
            _logger.LogWarning("No se pudo determinar una subred IPv4 local para escanear.");
            return (subnetLabel, []);
        }

        _logger.LogInformation("Iniciando escaneo LAN en {Subnet} ({Count} IPs candidatas)...", subnetLabel, ipsToScan.Count);

        var rttByIp = new System.Collections.Concurrent.ConcurrentDictionary<string, long>();
        using var semaphore = new SemaphoreSlim(Math.Clamp(opts.ScanMaxConcurrency, 8, 128));

        var sweepTasks = ipsToScan.Select(async ip =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(ip, Math.Min(opts.ProbeTimeoutMs, 1000)).WaitAsync(cancellationToken);
                if (reply.Status == IPStatus.Success)
                {
                    rttByIp[ip] = reply.RoundtripTime;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Ignore unreachable hosts during sweep
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(sweepTasks);

        // Read ARP table to enrich responding hosts with MAC addresses (and catch ARP-alive devices)
        var arpTable = await ReadArpTableAsync(cancellationToken);

        var candidateIps = new HashSet<string>(rttByIp.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var arpIp in arpTable.Keys)
        {
            if (ipsToScan.Contains(arpIp))
            {
                candidateIps.Add(arpIp);
            }
        }

        // Remove local machine IPs and gateway IP
        foreach (var localIp in localIps)
        {
            candidateIps.Remove(localIp);
        }

        if (!string.IsNullOrWhiteSpace(gatewayIp))
        {
            candidateIps.Remove(gatewayIp);
        }

        var discovered = new List<DiscoveredHost>();
        var resolveTasks = candidateIps.Select(async ip =>
        {
            var hasPing = rttByIp.TryGetValue(ip, out var rtt);
            arpTable.TryGetValue(ip, out var mac);

            // Only include hosts that either answered ping OR have a valid dynamic ARP entry and respond to a quick re-ping
            if (!hasPing)
            {
                try
                {
                    using var ping = new Ping();
                    var reply = await ping.SendPingAsync(ip, 600).WaitAsync(cancellationToken);
                    if (reply.Status == IPStatus.Success)
                    {
                        hasPing = true;
                        rtt = reply.RoundtripTime;
                    }
                }
                catch
                {
                    // Skip stale ARP entry that does not respond
                }
            }

            if (!hasPing)
            {
                return null;
            }

            var hostname = await TryResolveHostnameAsync(ip, cancellationToken);
            return new DiscoveredHost(ip, mac, hostname, null, rtt);
        });

        var resolved = await Task.WhenAll(resolveTasks);
        foreach (var host in resolved)
        {
            if (host is not null)
            {
                discovered.Add(host);
            }
        }

        discovered.Sort((a, b) => CompareIp(a.IpAddress, b.IpAddress));
        _logger.LogInformation("Escaneo LAN finalizado en {Subnet}: {Count} dispositivos activos detectados.", subnetLabel, discovered.Count);
        return (subnetLabel, discovered);
    }

    private static (string SubnetLabel, HashSet<string> Ips, HashSet<string> LocalIps, string? GatewayIp) ResolveScanTargets(MonitorOptions opts)
    {
        var localIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? primaryLocalIp = null;
        string? detectedGateway = !string.IsNullOrWhiteSpace(opts.GatewayIp) ? opts.GatewayIp.Trim() : null;

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var props = nic.GetIPProperties();
            var hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));

            if (hasGateway && detectedGateway is null)
            {
                detectedGateway = props.GatewayAddresses
                    .Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))
                    ?.ToString();
            }

            foreach (var unicast in props.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;

                var ipStr = unicast.Address.ToString();
                localIps.Add(ipStr);
                if (hasGateway && primaryLocalIp is null)
                {
                    primaryLocalIp = ipStr;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(opts.SubnetCidr) && TryExpandCidr(opts.SubnetCidr.Trim(), out var cidrIps))
        {
            return (opts.SubnetCidr.Trim(), cidrIps, localIps, detectedGateway);
        }

        if (primaryLocalIp is not null)
        {
            var parts = primaryLocalIp.Split('.');
            if (parts.Length == 4)
            {
                var prefix = $"{parts[0]}.{parts[1]}.{parts[2]}";
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 1; i <= 254; i++)
                {
                    set.Add($"{prefix}.{i}");
                }
                return ($"{prefix}.0/24", set, localIps, detectedGateway);
            }
        }

        return ("unknown", new HashSet<string>(), localIps, detectedGateway);
    }

    private static bool TryExpandCidr(string cidr, out HashSet<string> ips)
    {
        ips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = cidr.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var baseIp) || !int.TryParse(parts[1], out var prefixLen))
        {
            return false;
        }

        // Clamp to /22 minimum (1022 hosts) to prevent accidental giant scans
        if (prefixLen < 22 || prefixLen > 30)
        {
            return false;
        }

        var bytes = baseIp.GetAddressBytes();
        uint ipInt = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        uint mask = prefixLen == 0 ? 0 : uint.MaxValue << (32 - prefixLen);
        uint network = ipInt & mask;
        uint broadcast = network | ~mask;

        for (uint addr = network + 1; addr < broadcast; addr++)
        {
            var b = new[]
            {
                (byte)((addr >> 24) & 0xFF),
                (byte)((addr >> 16) & 0xFF),
                (byte)((addr >> 8) & 0xFF),
                (byte)(addr & 0xFF)
            };
            ips.Add(new IPAddress(b).ToString());
        }

        return true;
    }

    private static async Task<Dictionary<string, string>> ReadArpTableAsync(CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "arp",
                    Arguments = "-a",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var match = ArpLineRegex().Match(line);
                if (!match.Success)
                    continue;

                var ip = match.Groups[1].Value;
                var mac = match.Groups[2].Value.ToUpperInvariant();
                var entryType = match.Groups[3].Value;

                if (mac == "FF-FF-FF-FF-FF-FF" || mac.StartsWith("01-00-5E", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (entryType.Equals("dynamic", StringComparison.OrdinalIgnoreCase) ||
                    entryType.Equals("dinámico", StringComparison.OrdinalIgnoreCase) ||
                    entryType.Equals("dinamico", StringComparison.OrdinalIgnoreCase))
                {
                    result[ip] = mac;
                }
            }
        }
        catch
        {
            // Fallback gracefully if arp cannot be read
        }

        return result;
    }

    private static async Task<string?> TryResolveHostnameAsync(string ip, CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(600);
            var entry = await Dns.GetHostEntryAsync(ip).WaitAsync(timeoutCts.Token);
            if (!string.IsNullOrWhiteSpace(entry.HostName) && !entry.HostName.Equals(ip, StringComparison.OrdinalIgnoreCase))
            {
                return entry.HostName;
            }
        }
        catch
        {
            // Reverse DNS not available for most IoT devices
        }

        return null;
    }

    private static int CompareIp(string a, string b)
    {
        if (IPAddress.TryParse(a, out var ipA) && IPAddress.TryParse(b, out var ipB))
        {
            var bytesA = ipA.GetAddressBytes();
            var bytesB = ipB.GetAddressBytes();
            for (var i = 0; i < Math.Min(bytesA.Length, bytesB.Length); i++)
            {
                var cmp = bytesA[i].CompareTo(bytesB[i]);
                if (cmp != 0) return cmp;
            }
        }

        return string.CompareOrdinal(a, b);
    }
}
