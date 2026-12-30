using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace DetectorIot.Service.Infrastructure.Network;

public sealed record WolTargetInfo(string MacAddress, string BroadcastAddress, int Port = 9);

/// <summary>
/// Resolves the primary physical IPv4 interface MAC address and directed subnet broadcast for Wake-on-LAN.
/// </summary>
public static class LocalWolTargetResolver
{
    private static readonly string[] VirtualKeywords =
    [
        "vethernet",
        "hyper-v",
        "virtualbox",
        "vmware",
        "wsl",
        "loopback"
    ];

    public static string ComputeBroadcastAddress(IPAddress ipAddress, IPAddress subnetMask)
    {
        if (ipAddress.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("IP address must be IPv4.", nameof(ipAddress));
        if (subnetMask.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("Subnet mask must be IPv4.", nameof(subnetMask));

        var ipBytes = ipAddress.GetAddressBytes();
        var maskBytes = subnetMask.GetAddressBytes();
        var broadcastBytes = new byte[4];

        for (var i = 0; i < 4; i++)
        {
            broadcastBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);
        }

        return new IPAddress(broadcastBytes).ToString();
    }

    public static string FormatMacAddress(byte[] macBytes)
    {
        if (macBytes.Length != 6)
            throw new ArgumentException("MAC address must contain exactly 6 bytes.", nameof(macBytes));

        return string.Join("-", macBytes.Select(b => b.ToString("X2")));
    }

    public static WolTargetInfo? ResolvePrimaryTarget()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up)
                .Where(nic => nic.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Where(nic => !IsVirtualInterface(nic))
                .Select(nic => new { Nic = nic, Props = nic.GetIPProperties() })
                .Where(x => x.Props.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .OrderByDescending(x => x.Nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                .ThenByDescending(x => x.Nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .ToList();

            foreach (var candidate in candidates)
            {
                var macBytes = candidate.Nic.GetPhysicalAddress().GetAddressBytes();
                if (macBytes.Length != 6 || macBytes.All(b => b == 0))
                    continue;

                var unicast = candidate.Props.UnicastAddresses
                    .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask is not null);
                if (unicast?.IPv4Mask is null)
                    continue;

                var mac = FormatMacAddress(macBytes);
                var broadcast = ComputeBroadcastAddress(unicast.Address, unicast.IPv4Mask);
                return new WolTargetInfo(mac, broadcast, 9);
            }
        }
        catch
        {
            // Ignore interface enumeration failures; WoL metadata is optional.
        }

        return null;
    }

    private static bool IsVirtualInterface(NetworkInterface nic)
    {
        var name = nic.Name ?? string.Empty;
        var description = nic.Description ?? string.Empty;
        return VirtualKeywords.Any(kw =>
            name.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
            description.Contains(kw, StringComparison.OrdinalIgnoreCase));
    }
}
