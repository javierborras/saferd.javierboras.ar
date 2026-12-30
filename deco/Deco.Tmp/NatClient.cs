using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Deco.Tmp;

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
