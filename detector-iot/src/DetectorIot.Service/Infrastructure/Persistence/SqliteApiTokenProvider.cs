using System.Security.Cryptography;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqliteApiTokenProvider : IApiTokenProvider
{
    private const string SecretKey = "remote_api_token";
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _cached;

    public SqliteApiTokenProvider(SqliteConnectionFactory connectionFactory, IOptionsMonitor<MonitorOptions> options)
    {
        _connectionFactory = connectionFactory;
        _options = options;
    }

    public async Task<string> GetOrCreateTokenAsync(CancellationToken cancellationToken)
    {
        var configured = _options.CurrentValue.RemoteApiToken;
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.Trim();

        if (!string.IsNullOrWhiteSpace(_cached))
            return _cached;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(_cached))
                return _cached;

            await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
            await using (var readCmd = conn.CreateCommand())
            {
                readCmd.CommandText = "SELECT value FROM app_secrets WHERE key = $k;";
                readCmd.Parameters.AddWithValue("$k", SecretKey);
                if (await readCmd.ExecuteScalarAsync(cancellationToken) is string existing && !string.IsNullOrWhiteSpace(existing))
                {
                    _cached = existing;
                    return _cached;
                }
            }

            var bytes = RandomNumberGenerator.GetBytes(24);
            var token = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

            await using (var writeCmd = conn.CreateCommand())
            {
                writeCmd.CommandText = "INSERT OR REPLACE INTO app_secrets (key, value) VALUES ($k, $v);";
                writeCmd.Parameters.AddWithValue("$k", SecretKey);
                writeCmd.Parameters.AddWithValue("$v", token);
                await writeCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            _cached = token;
            return _cached;
        }
        finally
        {
            _lock.Release();
        }
    }
}
