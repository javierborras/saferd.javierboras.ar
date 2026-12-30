using System.Security.Cryptography;

namespace Deco.Tmp;

/// <summary>Serializes all changes and publishes only a verified mapping.</summary>
public sealed class Rotation(INatClient nat, string destination, string name = "RDP", int low = 49152, int high = 65535)
{
    private sealed class StaleRequestException : InvalidOperationException { }
    readonly SemaphoreSlim gate = new(1);
    int port;
    string? id;
    public int Current => Volatile.Read(ref port);
    private long verifiedMilliseconds;
    public DateTimeOffset VerifiedAt => DateTimeOffset.FromUnixTimeMilliseconds(Interlocked.Read(ref verifiedMilliseconds));
    public bool Suspended { get; private set; }
    public string? LastError { get; private set; }
    NatRule Select(IReadOnlyList<NatRule> rules)
    {
        var r = rules.Single(x => x.Name == name && x.InternalIp == destination && x.InternalPort == "3389" && x.Protocol is "tcp" or "all");
        if (string.IsNullOrEmpty(r.Id) || id != null && id != r.Id || rules.Count(x => x.Id == r.Id) != 1 ||
           !ushort.TryParse(r.ExternalPort, out var n) || n == 0) throw new InvalidDataException("Regla RDP ambigua o reemplazada");
        id = r.Id;
        return r;
    }
    static bool Covers(string value, int port)
    {
        foreach (var text in value.Split(','))
        {
            var bounds = text.Split('-');
            if (bounds.Length > 2 || !ushort.TryParse(bounds[0], out var a) || !ushort.TryParse(bounds[^1], out var b) || a > b)
                throw new InvalidDataException("Rango de puertos desconocido");
            if (port >= a && port <= b) return true;
        }
        return false;
    }
    public async Task<int> RefreshAsync(bool rotate = false, int? expected = null, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        bool sent = false;
        try
        {
            var before = await nat.ListAsync(ct);
            var target = Select(before);
            var active = int.Parse(target.ExternalPort);
            if (rotate)
            {
                if (expected != active)
                {
                    Volatile.Write(ref port, active);
                    throw new StaleRequestException();
                }
                if (Suspended || low < 1024 || high > 65535 || low > high)
                    throw new InvalidOperationException("Rotación suspendida, configuración inválida o puerto desactualizado");
                var choices = Enumerable.Range(low, high - low + 1).Where(p => p != 3389 && !before.Any(x => Covers(x.ExternalPort, p))).ToArray();
                if (choices.Length == 0) throw new InvalidOperationException("Sin puertos libres");
                var next = choices[RandomNumberGenerator.GetInt32(choices.Length)];
                sent = true;
                await nat.UpdateAsync(target with { ExternalPort = next.ToString() }, ct);
                var after = await nat.ListAsync(ct);
                var changed = Select(after);
                if (changed.ExternalPort != next.ToString() || changed.Protocol != target.Protocol ||
                   changed.ServiceType != target.ServiceType || before.Count != after.Count ||
                   before.Where(x => x.Id != target.Id).Any(old => !after.Any(old.SameAs)))
                    throw new InvalidDataException("Verificación de la tabla fallida");
                active = next;
            }
            Interlocked.Exchange(ref verifiedMilliseconds, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (!Suspended) LastError = null;
            Volatile.Write(ref port, active);
            return active;
        }
        catch (Exception ex)
        {
            if (sent) Suspended = true;
            if (sent || ex is not StaleRequestException) Volatile.Write(ref port, 0);
            LastError = ex.GetType().Name;
            throw;
        }
        finally { gate.Release(); }
    }
}
