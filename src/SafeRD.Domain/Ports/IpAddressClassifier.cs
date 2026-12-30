using System.Net;
using System.Net.Sockets;

namespace PortWatch.Application;

public static class IpAddressClassifier
{
    public static bool TryNormalize(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw) || raw is "-" or "::" or "0.0.0.0")
        {
            return false;
        }

        if (!IPAddress.TryParse(raw.Trim(), out var ip))
        {
            return false;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        normalized = ip.ToString();
        return true;
    }

    public static bool IsPublic(string? raw)
    {
        if (!TryNormalize(raw, out var normalized) || !IPAddress.TryParse(normalized, out var ip))
        {
            return false;
        }

        if (IPAddress.IsLoopback(ip))
        {
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ip.GetAddressBytes();
            if (bytes[0] == 10) return false;
            if (bytes[0] == 192 && bytes[1] == 168) return false;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return false;
            if (bytes[0] == 169 && bytes[1] == 254) return false;
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return false;
            return true;
        }

        return !ip.IsIPv6LinkLocal && !ip.IsIPv6SiteLocal && !ip.IsIPv6UniqueLocal;
    }
}
