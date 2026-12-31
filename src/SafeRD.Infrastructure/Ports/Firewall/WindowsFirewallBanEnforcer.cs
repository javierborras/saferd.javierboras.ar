using System.Net;
using Microsoft.Extensions.Logging;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;

namespace PortWatch.Infrastructure.Firewall;

public sealed class WindowsFirewallBanEnforcer : IFirewallBanEnforcer
{
    private readonly ILogger<WindowsFirewallBanEnforcer> _logger;
    private readonly object _gate = new();

    public WindowsFirewallBanEnforcer(ILogger<WindowsFirewallBanEnforcer> logger)
    {
        _logger = logger;
    }

    public void Ban(string ipAddress)
    {
        var ip = RequireIp(ipAddress);
        lock (_gate)
        {
            Unban(ip);
            RunNetsh($"advfirewall firewall add rule name=\"{RuleName(ip)}\" dir=in action=block remoteip={ip} enable=yes profile=any");
            _logger.LogInformation("Regla de firewall creada para {Ip}", ip);
        }
    }

    public void Unban(string ipAddress)
    {
        var ip = RequireIp(ipAddress);
        lock (_gate)
        {
            RunNetsh($"advfirewall firewall delete rule name=\"{RuleName(ip)}\"", ignoreErrors: true);
        }
    }

    private static string RequireIp(string ipAddress)
    {
        if (!IpAddressClassifier.TryNormalize(ipAddress, out var ip) || !IPAddress.TryParse(ip, out _))
        {
            throw new ArgumentException("IP inválida para firewall.", nameof(ipAddress));
        }

        return ip;
    }

    private static string RuleName(string ip) => $"PortWatch_Ban_{ip.Replace(':', '_')}";

    private void RunNetsh(string arguments, bool ignoreErrors = false)
        => SafeRD.ProcessExecution.Run("netsh.exe", arguments, TimeSpan.FromSeconds(15), ignoreErrors);
}
