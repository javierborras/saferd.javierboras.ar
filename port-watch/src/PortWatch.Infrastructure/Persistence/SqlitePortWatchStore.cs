using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Infrastructure.Persistence;

public sealed class SqlitePortWatchStore : IPortSnapshotStore, IPortEventRepository, IBanRepository
{
    private readonly string _connectionString;

    public SqlitePortWatchStore(IOptions<PortWatchOptions> options)
    {
        var path = options.Value.DatabasePath;
        if (!Path.IsPathRooted(path))
        {
            path = Path.Combine(AppContext.BaseDirectory, path);
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS snapshot (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                captured_utc TEXT NOT NULL,
                payload_json TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                timestamp_utc TEXT NOT NULL,
                kind INTEGER NOT NULL,
                severity INTEGER NOT NULL,
                local_port INTEGER NOT NULL,
                message TEXT NOT NULL,
                details TEXT NULL,
                alerted INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_events_timestamp ON events(timestamp_utc DESC);

            CREATE TABLE IF NOT EXISTS log_cursor (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                record_id INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS failed_logons (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                record_id INTEGER NOT NULL UNIQUE,
                timestamp_utc TEXT NOT NULL,
                ip_address TEXT NOT NULL,
                target_user TEXT NULL,
                logon_type TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_failed_logons_ip_time ON failed_logons(ip_address, timestamp_utc);

            CREATE TABLE IF NOT EXISTS bans (
                ip_address TEXT PRIMARY KEY,
                reason TEXT NOT NULL,
                banned_at_utc TEXT NOT NULL,
                expires_at_utc TEXT NOT NULL,
                failure_count INTEGER NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<PortSnapshot?> GetLastAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload_json FROM snapshot WHERE id = 1;";
        var json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(json)
            ? null
            : System.Text.Json.JsonSerializer.Deserialize<PortSnapshot>(json);
    }

    public async Task SaveAsync(PortSnapshot snapshot, CancellationToken cancellationToken)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(snapshot);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO snapshot (id, captured_utc, payload_json)
            VALUES (1, $captured, $payload)
            ON CONFLICT(id) DO UPDATE SET captured_utc = $captured, payload_json = $payload;
            """;
        command.Parameters.AddWithValue("$captured", snapshot.CapturedUtc.ToString("O"));
        command.Parameters.AddWithValue("$payload", json);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task AppendAsync(PortWatchEvent watchEvent, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO events (timestamp_utc, kind, severity, local_port, message, details, alerted)
            VALUES ($ts, $kind, $severity, $port, $message, $details, $alerted);
            """;
        command.Parameters.AddWithValue("$ts", watchEvent.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$kind", (int)watchEvent.Kind);
        command.Parameters.AddWithValue("$severity", (int)watchEvent.Severity);
        command.Parameters.AddWithValue("$port", watchEvent.LocalPort);
        command.Parameters.AddWithValue("$message", watchEvent.Message);
        command.Parameters.AddWithValue("$details", (object?)watchEvent.Details ?? DBNull.Value);
        command.Parameters.AddWithValue("$alerted", watchEvent.Alerted ? 1 : 0);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PortWatchEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, timestamp_utc, kind, severity, local_port, message, details, alerted
            FROM events
            ORDER BY id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 200));

        var events = new List<PortWatchEvent>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(new PortWatchEvent(
                reader.GetInt64(0),
                DateTimeOffset.Parse(reader.GetString(1)),
                (PortChangeKind)reader.GetInt32(2),
                (AlertSeverity)reader.GetInt32(3),
                reader.GetInt32(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetInt32(7) == 1));
        }

        return events;
    }

    public async Task<long> GetLogCursorAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT record_id FROM log_cursor WHERE id = 1;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is long id ? id : value is int i ? i : 0;
    }

    public async Task SaveLogCursorAsync(long recordId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO log_cursor (id, record_id) VALUES (1, $id)
            ON CONFLICT(id) DO UPDATE SET record_id = $id;
            """;
        command.Parameters.AddWithValue("$id", recordId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> CountRecentFailuresAsync(string ipAddress, DateTimeOffset sinceUtc, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM failed_logons
            WHERE ip_address = $ip AND timestamp_utc >= $since;
            """;
        command.Parameters.AddWithValue("$ip", ipAddress);
        command.Parameters.AddWithValue("$since", sinceUtc.ToString("O"));
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(value);
    }

    public async Task AddFailureAsync(FailedLogonAttempt attempt, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR IGNORE INTO failed_logons (record_id, timestamp_utc, ip_address, target_user, logon_type)
            VALUES ($record, $ts, $ip, $user, $type);
            """;
        command.Parameters.AddWithValue("$record", attempt.RecordId);
        command.Parameters.AddWithValue("$ts", attempt.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$ip", attempt.IpAddress);
        command.Parameters.AddWithValue("$user", (object?)attempt.TargetUser ?? DBNull.Value);
        command.Parameters.AddWithValue("$type", (object?)attempt.LogonType ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpsertBanAsync(FirewallBan ban, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO bans (ip_address, reason, banned_at_utc, expires_at_utc, failure_count)
            VALUES ($ip, $reason, $banned, $expires, $failures)
            ON CONFLICT(ip_address) DO UPDATE SET
                reason = $reason,
                banned_at_utc = $banned,
                expires_at_utc = $expires,
                failure_count = $failures;
            """;
        command.Parameters.AddWithValue("$ip", ban.IpAddress);
        command.Parameters.AddWithValue("$reason", ban.Reason);
        command.Parameters.AddWithValue("$banned", ban.BannedAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$expires", ban.ExpiresAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$failures", ban.FailureCount);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<FirewallBan?> GetBanAsync(string ipAddress, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT ip_address, reason, banned_at_utc, expires_at_utc, failure_count
            FROM bans WHERE ip_address = $ip;
            """;
        command.Parameters.AddWithValue("$ip", ipAddress);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadBan(reader) : null;
    }

    public Task<IReadOnlyList<FirewallBan>> GetActiveBansAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
        QueryBansAsync("expires_at_utc > $now", utcNow, cancellationToken);

    public Task<IReadOnlyList<FirewallBan>> GetExpiredBansAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
        QueryBansAsync("expires_at_utc <= $now", utcNow, cancellationToken);

    public async Task RemoveBanAsync(string ipAddress, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM bans WHERE ip_address = $ip;";
        command.Parameters.AddWithValue("$ip", ipAddress);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<FirewallBan>> QueryBansAsync(string where, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT ip_address, reason, banned_at_utc, expires_at_utc, failure_count
            FROM bans WHERE {where}
            ORDER BY banned_at_utc DESC;
            """;
        command.Parameters.AddWithValue("$now", utcNow.ToString("O"));
        var bans = new List<FirewallBan>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            bans.Add(ReadBan(reader));
        }

        return bans;
    }

    private static FirewallBan ReadBan(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            DateTimeOffset.Parse(reader.GetString(2)),
            DateTimeOffset.Parse(reader.GetString(3)),
            reader.GetInt32(4));

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
