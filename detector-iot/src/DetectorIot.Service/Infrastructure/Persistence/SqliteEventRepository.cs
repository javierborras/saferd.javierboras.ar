using System.Globalization;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Data.Sqlite;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqliteEventRepository : IEventRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteEventRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task AppendAsync(string eventType, string severity, string message, string? details, DateTimeOffset timestampUtc, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO events (timestamp_utc, event_type, severity, message, details)
            VALUES ($ts, $type, $sev, $msg, $details);
            """;
        cmd.Parameters.AddWithValue("$ts", timestampUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$type", eventType);
        cmd.Parameters.AddWithValue("$sev", severity);
        cmd.Parameters.AddWithValue("$msg", message);
        cmd.Parameters.AddWithValue("$details", (object?)details ?? DBNull.Value);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MonitorEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        var list = new List<MonitorEvent>();
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, timestamp_utc, event_type, severity, message, details
            FROM events
            ORDER BY id DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(Map(reader));
        }

        return list;
    }

    public async Task<IReadOnlyList<MonitorEvent>> GetSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken)
    {
        var list = new List<MonitorEvent>();
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, timestamp_utc, event_type, severity, message, details
            FROM events
            WHERE timestamp_utc >= $since
            ORDER BY id DESC;
            """;
        cmd.Parameters.AddWithValue("$since", sinceUtc.ToString("O", CultureInfo.InvariantCulture));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(Map(reader));
        }

        return list;
    }

    private static MonitorEvent Map(SqliteDataReader r) => new(
        r.GetInt64(0),
        DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture),
        r.GetString(2),
        r.GetString(3),
        r.GetString(4),
        r.IsDBNull(5) ? null : r.GetString(5));
}
