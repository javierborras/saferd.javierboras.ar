using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Deco.Tmp;

public sealed record NatRule(string Id, string Name, string Protocol, string ExternalPort, string InternalIp, string InternalPort, string ServiceType = "custom")
{
    public static NatRule Create(string name, string protocol, int externalPort, string ip, int internalPort)
        => new("", name, protocol, externalPort.ToString(), ip, internalPort.ToString());
    internal JsonObject? Original { get; init; }
    internal JsonObject Payload(bool edit)
    {
        if (edit == string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name) || Name.Length > 32 ||
            Protocol is not ("tcp" or "udp" or "all") || !IPAddress.TryParse(InternalIp, out var ip) ||
            ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) throw new ArgumentException("Regla inválida");
        static bool Port(string s) => ushort.TryParse(s, out var n) && n > 0 && s == n.ToString();
        if (!Port(ExternalPort) || !Port(InternalPort)) throw new ArgumentException("Se requiere un puerto individual");
        var p = Original?.DeepClone().AsObject() ?? new JsonObject();
        p["service_name"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Name));
        p["protocol"] = Protocol; p["service_type"] = ServiceType; p["external_port"] = ExternalPort;
        p["internal_ip"] = InternalIp; p["internal_port"] = InternalPort;
        if (edit) p["port_forwarding_id"] = Id;
        return p;
    }
    internal static NatRule Parse(JsonNode? item)
    {
        var p = item!.AsObject();
        string Get(string key) => p[key]?.ToString() ?? throw new InvalidDataException(key);
        return new NatRule(Get("port_forwarding_id"), Encoding.UTF8.GetString(Convert.FromBase64String(Get("service_name"))),
          Get("protocol"), Get("external_port"), Get("internal_ip"), Get("internal_port"), Get("service_type"))
        { Original = p };
    }
    public bool SameAs(NatRule other) => this with { Original = null } == other with { Original = null } && JsonNode.DeepEquals(Original, other.Original);
}
public interface INatReader
{
    Task<IReadOnlyList<NatRule>> ListAsync(CancellationToken ct = default);
}
public interface INatWriter
{
    Task UpdateAsync(NatRule rule, CancellationToken ct = default);
}
public interface INatClient : INatReader, INatWriter { }
