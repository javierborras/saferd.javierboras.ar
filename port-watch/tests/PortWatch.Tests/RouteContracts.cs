using Xunit;

public class RouteContracts
{
    [Fact]
    public void DomainHasNoInfrastructureDependencies()
    {
        var assembly = typeof(Deco.Tmp.PortSelection).Assembly;
        Assert.All(assembly.GetReferencedAssemblies(), dependency =>
            Assert.True(dependency.Name!.StartsWith("System.") && !dependency.Name.StartsWith("System.Net.Http")));
        Assert.Equal(51003, Deco.Tmp.PortSelection.Choose(51000, 51003, ["51000-51001"], count => count - 1));
    }

    [Theory]
    [InlineData("PortWatch.Service/Program.cs", "Get:status Post:scan Get:bans Post:bans/unban")]
    [InlineData("DetectorIot.Service/Api/DashboardEndpoints.cs", "Get:status Get:ports Post:integrations/portwatch Post:scan Post:check Post:devices/{id}/status Post:outage/ack Post:notifications/test Post:notifications/test-push Post:notifications/daily Get:push/public-key Get:push/subscriptions Post:push/subscribe Post:push/unsubscribe Get:mobile/pairing")]
    public void LocalRouteInventory(string path, string contracts)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "SafeRD.slnx"))) root = root.Parent!;
        var ports = path.StartsWith("PortWatch");
        var source = File.ReadAllText(Path.Combine(root.FullName, ports ? "port-watch/src" : "detector-iot/src", path));
        if (!ports) Assert.Contains("MapGroup(\"/api\")", source);
        foreach (var contract in contracts.Split(' '))
        {
            var parts = contract.Split(':');
            Assert.Contains($"Map{parts[0]}(\"{(ports ? "/api" : "")}/{parts[1]}\"", source);
        }
    }
}
