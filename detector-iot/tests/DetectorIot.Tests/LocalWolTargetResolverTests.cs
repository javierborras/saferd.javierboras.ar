using System.Net;
using DetectorIot.Service.Infrastructure.Network;

namespace DetectorIot.Tests;

public class LocalWolTargetResolverTests
{
    [Theory]
    [InlineData("192.168.68.105", "255.255.252.0", "192.168.71.255")]
    [InlineData("192.168.1.42", "255.255.255.0", "192.168.1.255")]
    [InlineData("10.20.30.40", "255.255.0.0", "10.20.255.255")]
    public void ComputeBroadcastAddress_ReturnsExpectedIpv4Broadcast(string ip, string mask, string expected)
    {
        var result = LocalWolTargetResolver.ComputeBroadcastAddress(
            IPAddress.Parse(ip),
            IPAddress.Parse(mask));

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FormatMacAddress_FormatsUppercaseDashSeparated()
    {
        var macBytes = new byte[] { 0x04, 0x0E, 0x3C, 0x17, 0xD0, 0x84 };
        var result = LocalWolTargetResolver.FormatMacAddress(macBytes);

        Assert.Equal("04-0E-3C-17-D0-84", result);
    }

    [Fact]
    public void ComputeBroadcastAddress_RejectsNonIpv4()
    {
        Assert.Throws<ArgumentException>(() =>
            LocalWolTargetResolver.ComputeBroadcastAddress(IPAddress.IPv6Loopback, IPAddress.Parse("255.255.255.0")));
    }

    [Fact]
    public void FormatMacAddress_RejectsInvalidLength()
    {
        Assert.Throws<ArgumentException>(() =>
            LocalWolTargetResolver.FormatMacAddress(new byte[] { 0x01, 0x02, 0x03 }));
    }
}
