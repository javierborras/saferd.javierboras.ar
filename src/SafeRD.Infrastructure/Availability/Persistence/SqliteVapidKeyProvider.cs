using System.Security.Cryptography;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqliteVapidKeyProvider : IVapidKeyProvider
{
    private const string PublicKeyName = "vapid_public_key";
    private const string PrivateKeyName = "vapid_private_key";

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IOptionsMonitor<SmtpOptions> _smtpOptions;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private VapidKeyPair? _cached;

    public SqliteVapidKeyProvider(SqliteConnectionFactory connectionFactory, IOptionsMonitor<SmtpOptions> smtpOptions)
    {
        _connectionFactory = connectionFactory;
        _smtpOptions = smtpOptions;
    }

    public async Task<VapidKeyPair> GetOrCreateKeysAsync(CancellationToken cancellationToken)
    {
        if (_cached is not null)
            return _cached;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_cached is not null)
                return _cached;

            var subjectEmail = _smtpOptions.CurrentValue.FromAddress;
            var subject = !string.IsNullOrWhiteSpace(subjectEmail)
                ? $"mailto:{subjectEmail.Trim()}"
                : "mailto:admin@detector-iot.local";

            await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

            var existingPub = await ReadSecretAsync(conn, PublicKeyName, cancellationToken);
            var existingPriv = await ReadSecretAsync(conn, PrivateKeyName, cancellationToken);

            if (!string.IsNullOrWhiteSpace(existingPub) && !string.IsNullOrWhiteSpace(existingPriv))
            {
                _cached = new VapidKeyPair(existingPub, existingPriv, subject);
                return _cached;
            }

            // Generate standard P-256 ECDSA VAPID key pair
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var p = ecdsa.ExportParameters(includePrivateParameters: true);

            var pubBytes = new byte[65];
            pubBytes[0] = 0x04;
            Buffer.BlockCopy(p.Q.X!, 0, pubBytes, 1, 32);
            Buffer.BlockCopy(p.Q.Y!, 0, pubBytes, 33, 32);

            var pubB64Url = ToBase64Url(pubBytes);
            var privB64Url = ToBase64Url(p.D!);

            await WriteSecretAsync(conn, PublicKeyName, pubB64Url, cancellationToken);
            await WriteSecretAsync(conn, PrivateKeyName, privB64Url, cancellationToken);

            _cached = new VapidKeyPair(pubB64Url, privB64Url, subject);
            return _cached;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<string?> ReadSecretAsync(Microsoft.Data.Sqlite.SqliteConnection conn, string key, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_secrets WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result as string;
    }

    private static async Task WriteSecretAsync(Microsoft.Data.Sqlite.SqliteConnection conn, string key, string value, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO app_secrets (key, value) VALUES ($k, $v);";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
