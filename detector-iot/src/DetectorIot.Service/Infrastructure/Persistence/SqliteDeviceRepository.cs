using System.Globalization;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Data.Sqlite;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqliteDeviceRepository : IDeviceRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteDeviceRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<CanaryDevice>> GetAllAsync(CancellationToken cancellationToken)
    {
        var list = new List<CanaryDevice>();
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, ip_address, mac_address, hostname, preferred_tcp_port, status, exclusion_reason,
                   reliability_score, total_probes, successful_probes, consecutive_failures,
                   last_probe_up, last_rtt_ms, last_probe_detail, first_seen_utc, last_seen_utc, last_checked_utc
            FROM devices;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(Map(reader));
        }

        return list;
    }

    public async Task<CanaryDevice?> GetByIdAsync(string id, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, ip_address, mac_address, hostname, preferred_tcp_port, status, exclusion_reason,
                   reliability_score, total_probes, successful_probes, consecutive_failures,
                   last_probe_up, last_rtt_ms, last_probe_detail, first_seen_utc, last_seen_utc, last_checked_utc
            FROM devices WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task UpsertAsync(CanaryDevice device, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO devices (
                id, ip_address, mac_address, hostname, preferred_tcp_port, status, exclusion_reason,
                reliability_score, total_probes, successful_probes, consecutive_failures,
                last_probe_up, last_rtt_ms, last_probe_detail, first_seen_utc, last_seen_utc, last_checked_utc
            ) VALUES (
                $id, $ip, $mac, $host, $port, $status, $reason,
                $score, $total, $succ, $fails,
                $up, $rtt, $detail, $first, $lastSeen, $lastChecked
            )
            ON CONFLICT(id) DO UPDATE SET
                ip_address = excluded.ip_address,
                mac_address = COALESCE(excluded.mac_address, devices.mac_address),
                hostname = COALESCE(excluded.hostname, devices.hostname),
                preferred_tcp_port = COALESCE(excluded.preferred_tcp_port, devices.preferred_tcp_port),
                status = excluded.status,
                exclusion_reason = excluded.exclusion_reason,
                reliability_score = excluded.reliability_score,
                total_probes = excluded.total_probes,
                successful_probes = excluded.successful_probes,
                consecutive_failures = excluded.consecutive_failures,
                last_probe_up = excluded.last_probe_up,
                last_rtt_ms = excluded.last_rtt_ms,
                last_probe_detail = excluded.last_probe_detail,
                last_seen_utc = excluded.last_seen_utc,
                last_checked_utc = excluded.last_checked_utc;
            """;

        cmd.Parameters.AddWithValue("$id", device.Id);
        cmd.Parameters.AddWithValue("$ip", device.IpAddress);
        cmd.Parameters.AddWithValue("$mac", (object?)device.MacAddress ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$host", (object?)device.Hostname ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$port", (object?)device.PreferredTcpPort ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$status", (int)device.Status);
        cmd.Parameters.AddWithValue("$reason", (object?)device.ExclusionReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$score", device.ReliabilityScore);
        cmd.Parameters.AddWithValue("$total", device.TotalProbes);
        cmd.Parameters.AddWithValue("$succ", device.SuccessfulProbes);
        cmd.Parameters.AddWithValue("$fails", device.ConsecutiveFailures);
        cmd.Parameters.AddWithValue("$up", device.LastProbeUp ? 1 : 0);
        cmd.Parameters.AddWithValue("$rtt", (object?)device.LastRttMs ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$detail", (object?)device.LastProbeDetail ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$first", device.FirstSeenUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$lastSeen", device.LastSeenUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$lastChecked", device.LastCheckedUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateStatusAsync(string id, CanaryStatus status, string? exclusionReason, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE devices
            SET status = $status, exclusion_reason = $reason
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$status", (int)status);
        cmd.Parameters.AddWithValue("$reason", (object?)exclusionReason ?? DBNull.Value);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static CanaryDevice Map(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        IpAddress = r.GetString(1),
        MacAddress = r.IsDBNull(2) ? null : r.GetString(2),
        Hostname = r.IsDBNull(3) ? null : r.GetString(3),
        PreferredTcpPort = r.IsDBNull(4) ? null : r.GetInt32(4),
        Status = (CanaryStatus)r.GetInt32(5),
        ExclusionReason = r.IsDBNull(6) ? null : r.GetString(6),
        ReliabilityScore = r.GetDouble(7),
        TotalProbes = r.GetInt32(8),
        SuccessfulProbes = r.GetInt32(9),
        ConsecutiveFailures = r.GetInt32(10),
        LastProbeUp = r.GetInt32(11) == 1,
        LastRttMs = r.IsDBNull(12) ? null : r.GetInt64(12),
        LastProbeDetail = r.IsDBNull(13) ? null : r.GetString(13),
        FirstSeenUtc = DateTimeOffset.Parse(r.GetString(14), CultureInfo.InvariantCulture),
        LastSeenUtc = DateTimeOffset.Parse(r.GetString(15), CultureInfo.InvariantCulture),
        LastCheckedUtc = r.IsDBNull(16) ? null : DateTimeOffset.Parse(r.GetString(16), CultureInfo.InvariantCulture)
    };
}
