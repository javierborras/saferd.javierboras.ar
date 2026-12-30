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
public interface INatClient
{
    Task<IReadOnlyList<NatRule>> ListAsync(CancellationToken ct = default);
    Task UpdateAsync(NatRule rule, CancellationToken ct = default);
}
public sealed class NatClient(string host, string certificateSha256, string email, string password) : INatClient, IDisposable
{
    internal Func<ushort, byte[], CancellationToken, Task<byte[]>>? TestTransport { get; init; }
    readonly SemaphoreSlim gate = new(1);
    Session? session;
    async Task<JsonNode?> Call(ushort op, JsonObject? parameters, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            if (session == null && TestTransport == null)
            {
                session = new Session();
                await session.Open(host, certificateSha256, email, password, timeout.Token);
            }
            var body = new JsonObject { ["config_version"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
            if (parameters != null) body["params"] = parameters;
            var transport = TestTransport ?? session!.Request;
            var bytes = await transport(op, JsonSerializer.SerializeToUtf8Bytes(body), timeout.Token);
            var reply = JsonNode.Parse(bytes)!.AsObject();
            if (reply["error_code"]?.ToString() != "0") throw new InvalidDataException($"API {op:X4} error {reply["error_code"]}");
            return reply["result"];
        }
        catch { session?.Dispose(); session = null; throw; }
        finally { gate.Release(); }
    }
    public async Task<IReadOnlyList<NatRule>> ListAsync(CancellationToken ct = default)
        => (await Call(0x40B0, null, ct))!["port_forwarding_list"]!.AsArray().Select(NatRule.Parse).ToArray();
    public async Task<string> AddAsync(NatRule rule, CancellationToken ct = default)
        => (await Call(0x40B1, rule.Payload(false), ct))!["port_forwarding_id"]!.ToString();
    public async Task UpdateAsync(NatRule rule, CancellationToken ct = default)
        => await Call(0x40B2, rule.Payload(true), ct);
    public async Task DeleteAsync(string id, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        await Call(0x40B3, new JsonObject { ["port_forwarding_id"] = id }, ct);
    }
    public void Dispose() { session?.Dispose(); gate.Dispose(); }
}
