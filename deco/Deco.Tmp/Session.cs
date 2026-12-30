using System.IO.Hashing;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Org.BouncyCastle.Asn1.Nist;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Deco.Tmp;

// Wire format and TP-Link PAKE profile adapted from oscnord/deco-mcp (MIT).
internal sealed class Session : IDisposable
{
    readonly TcpClient tcp = new();
    SslStream tls = null!;
    AesCcm? cipher;
    byte[] iv = [];
    uint seq = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4)), tmp;
    ushort tx;
    static byte[] Kdf(byte[] key, string info, int size, string? salt = null) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, key, size, salt == null ? null : Encoding.ASCII.GetBytes(salt), Encoding.ASCII.GetBytes(info));
    static void Require(bool ok, string message = "Respuesta TMP inválida")
    {
        if (!ok) throw new InvalidDataException(message);
    }
    public async Task Open(string host, string pin, string email, string password, CancellationToken ct)
    {
        await tcp.ConnectAsync(host, 30001, ct);
        tls = new SslStream(tcp.GetStream(), false, (_, cert, _, _) => cert != null &&
            string.Equals(cert.GetCertHashString(HashAlgorithmName.SHA256), pin, StringComparison.OrdinalIgnoreCase));
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, ct);
        email = email.Trim().ToLowerInvariant();
        var random = RandomNumberGenerator.GetBytes(32);
        var reg = await Auth(new
        {
            sub_method = "pake_register",
            username = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email))),
            user_random = random,
            cipher_suites = new[] { 1 },
            encryption = new[] { "aes_128_ccm" },
            passcode_type = "userpw"
        }, ct);
        Require(!reg.TryGetProperty("extra_crypt", out _), "Perfil de login no compatible");
        var n = reg.GetProperty("iterations").GetInt32();
        Require(n is >= 1 and <= 1000000);
        byte[] Field(string name) => reg.GetProperty(name).GetBytesFromBase64();
        var derived = Rfc2898DeriveBytes.Pbkdf2(email + "/" + password, Field("dev_salt"), n, HashAlgorithmName.SHA256, 80);
        var curve = NistNamedCurves.GetByName("P-256");
        var m = curve.Curve.DecodePoint(Convert.FromHexString("02886e2f97ace46e55ba9dd7242579f2993b64e16ef3dcab95afd497333d8fa12f"));
        var mask = curve.Curve.DecodePoint(Convert.FromHexString("03d8bbd6c639c62937b04d997f38c3770719c629d7014d49a24b4f98baa1292b49"));
        var w0 = new BigInteger(1, derived[..40]).Mod(curve.N);
        var w1 = new BigInteger(1, derived[40..]).Mod(curve.N);
        CryptographicOperations.ZeroMemory(derived);
        var x = Org.BouncyCastle.Utilities.BigIntegers.CreateRandomInRange(BigInteger.One, curve.N.Subtract(BigInteger.One), new SecureRandom());
        var X = curve.G.Multiply(x).Add(m.Multiply(w0)).GetEncoded(false);
        var y = curve.Curve.DecodePoint(Field("dev_share"));
        var Y = y.GetEncoded(false);
        var u = y.Subtract(mask.Multiply(w0));
        Require(!y.IsInfinity && y.IsValid() && !u.IsInfinity && w1.SignValue != 0);
        byte[] context = SHA256.HashData((byte[])[.. "PAKE V1"u8, .. random, .. Field("dev_random")]);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        byte[][] parts = [context,[],[],m.GetEncoded(false),mask.GetEncoded(false),X,Y,
            u.Multiply(x).GetEncoded(false),u.Multiply(w1).GetEncoded(false),
            Org.BouncyCastle.Utilities.BigIntegers.AsUnsignedByteArray(32,w0)];
        foreach (var part in parts) { writer.Write((long)part.Length); writer.Write(part); }
        var main = SHA256.HashData(stream.ToArray());
        var confirm = Kdf(main, "ConfirmationKeys", 64);
        var share = await Auth(new { sub_method = "pake_share", user_share = X, user_confirm = HMACSHA256.HashData(confirm[..32], Y) }, ct);
        Require(CryptographicOperations.FixedTimeEquals(share.GetProperty("dev_confirm").GetBytesFromBase64(), HMACSHA256.HashData(confirm[32..], X)), "Confirmación de sesión inválida");
        var secret = Kdf(main, "SharedKey", 32);
        cipher = new AesCcm(Kdf(secret, "tp-kdf-info-aes128-key", 16, "tp-kdf-salt-aes128-key"));
        iv = Kdf(secret, "tp-kdf-info-aes128-iv", 8, "tp-kdf-salt-aes128-iv");
        await Request(1, [], ct);
    }
    async Task<JsonElement> Auth(object parameters, CancellationToken ct)
    {
        await Send(1, JsonSerializer.SerializeToUtf8Bytes(new { method = "login", @params = parameters }), ct);
        var json = JsonSerializer.Deserialize<JsonElement>(await Receive(1, ct));
        Require(json.GetProperty("error_code").GetInt32() == 0, "Login rechazado");
        return json.GetProperty("result");
    }
    static void Stamp(byte[] data, int pos, uint magic, bool verify = false)
    {
        var got = ReadUInt32BigEndian(data.AsSpan(pos));
        WriteUInt32BigEndian(data.AsSpan(pos), magic);
        var crc = Crc32.HashToUInt32(data);
        Require(!verify || got == crc, "CRC inválido");
        WriteUInt32BigEndian(data.AsSpan(pos), crc);
    }
    async Task Send(byte type, byte[] body, CancellationToken ct)
    {
        var frame = new byte[24 + body.Length + (type == 2 ? 16 : 0)];
        frame[0] = frame[1] = 1; frame[2] = type;
        WriteUInt32BigEndian(frame.AsSpan(4), (uint)frame.Length - 24);
        WriteUInt32LittleEndian(frame.AsSpan(16), seq++);
        if (type == 2)
        {
            "TMP"u8.CopyTo(frame.AsSpan(8));
            cipher!.Encrypt([.. iv, .. frame[16..20]], body, frame.AsSpan(24, body.Length), frame.AsSpan(frame.Length - 16));
        }
        else body.CopyTo(frame, 24);
        Stamp(frame, 20, 0x92BF30ED);
        await tls.WriteAsync(frame, ct);
    }
    async Task<byte[]> Receive(byte type, CancellationToken ct)
    {
        byte[] h = new byte[24];
        await tls.ReadExactlyAsync(h, ct);
        var len = ReadUInt32BigEndian(h.AsSpan(4));
        Require(h[2] == type && len <= 65552);
        Array.Resize(ref h, 24 + (int)len);
        await tls.ReadExactlyAsync(h.AsMemory(24), ct);
        Stamp(h, 20, 0x92BF30ED, true);
        if (type == 1) return h[24..];
        Require(len >= 16);
        var plain = new byte[len - 16];
        cipher!.Decrypt([.. iv, .. h[16..20]], h.AsSpan(24, plain.Length), h.AsSpan(h.Length - 16), plain);
        return plain;
    }
    public async Task<byte[]> Request(ushort op, byte[] body, CancellationToken ct)
    {
        Require(body.Length <= 65500);
        var id = tx++;
        using var output = new MemoryStream();
        while (true)
        {
            var b = new byte[36 + body.Length];
            b[0] = b[1] = b[16] = 1; b[2] = 5; b[17] = 2; b[20] = output.Length == 0 ? (byte)2 : (byte)4;
            WriteUInt16BigEndian(b.AsSpan(4), (ushort)(b.Length - 16));
            WriteUInt32BigEndian(b.AsSpan(8), ++tmp);
            WriteUInt16BigEndian(b.AsSpan(18), op);
            WriteUInt16BigEndian(b.AsSpan(22), id);
            WriteUInt32BigEndian(b.AsSpan(24), Crc32.HashToUInt32(body));
            WriteUInt32BigEndian(b.AsSpan(28), (uint)body.Length);
            WriteUInt32BigEndian(b.AsSpan(32), (uint)output.Length);
            body.CopyTo(b, 36);
            Stamp(b, 12, 0x5A6B7C8D);
            await Send(2, b, ct);
            while (true)
            {
                var r = await Receive(2, ct);
                Require(r.Length >= 4);
                if (r[2] == 4) { await Send(2, [1, 1, 4, 0], ct); continue; }
                if (r[2] != 5) continue;
                Require(r.Length >= 36 && ReadUInt16BigEndian(r.AsSpan(4)) == r.Length - 16);
                Stamp(r, 12, 0x5A6B7C8D, true);
                if (ReadUInt16BigEndian(r.AsSpan(18)) != op || ReadUInt16BigEndian(r.AsSpan(22)) != id) continue;
                Require(r[21] == 0, $"TMP {op:X4} error {r[21]}");
                var total = ReadUInt32BigEndian(r.AsSpan(28));
                Require(r[20] == 5 && ReadUInt32BigEndian(r.AsSpan(32)) == output.Length && total <= 1048576);
                output.Write(r, 36, r.Length - 36);
                Require(output.Length <= total);
                if (output.Length == total)
                {
                    var result = output.ToArray();
                    Require(total == 0 || Crc32.HashToUInt32(result) == ReadUInt32BigEndian(r.AsSpan(24)));
                    return result;
                }
                Require(r.Length > 36);
                body = [];
                break;
            }
        }
    }
    public void Dispose() { cipher?.Dispose(); tls?.Dispose(); tcp.Dispose(); }
}
