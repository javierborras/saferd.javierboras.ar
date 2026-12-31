using System.Globalization;
using Microsoft.Data.Sqlite;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqliteStateRepository : IStateRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteStateRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<PersistedMonitorState> GetAsync(CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        return await ReadAsync(conn, null, cancellationToken);
    }

    private static async Task<PersistedMonitorState> ReadAsync(SqliteConnection conn, SqliteTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            SELECT state, outage_started_utc, last_scan_utc, last_check_utc, last_daily_report_utc, last_check_summary, previous_power_scheme_guid,
                   outage_acknowledged_utc, outage_acknowledged_by, last_push_alert_utc, last_email_alert_utc, push_alert_count, email_alert_count, last_recovery_utc
            FROM monitor_state WHERE id = 1;
            """;

        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken))
        {
            return new PersistedMonitorState(MonitorState.Online, null, null, null, null, null);
        }

        return new PersistedMonitorState(
            (MonitorState)r.GetInt32(0),
            r.IsDBNull(1) ? null : DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture),
            r.IsDBNull(2) ? null : DateTimeOffset.Parse(r.GetString(2), CultureInfo.InvariantCulture),
            r.IsDBNull(3) ? null : DateTimeOffset.Parse(r.GetString(3), CultureInfo.InvariantCulture),
            r.IsDBNull(4) ? null : DateTimeOffset.Parse(r.GetString(4), CultureInfo.InvariantCulture),
            r.IsDBNull(5) ? null : r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6),
            r.IsDBNull(7) ? null : DateTimeOffset.Parse(r.GetString(7), CultureInfo.InvariantCulture),
            r.IsDBNull(8) ? null : r.GetString(8),
            r.IsDBNull(9) ? null : DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
            r.IsDBNull(10) ? null : DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            r.IsDBNull(11) ? 0 : r.GetInt32(11),
            r.IsDBNull(12) ? 0 : r.GetInt32(12),
            r.IsDBNull(13) ? null : DateTimeOffset.Parse(r.GetString(13), CultureInfo.InvariantCulture));
    }

    public async Task SaveAsync(PersistedMonitorState expected, PersistedMonitorState state, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var transaction = conn.BeginTransaction(deferred: false);
        if (await ReadAsync(conn, transaction, cancellationToken) != expected)
            throw new InvalidOperationException("El estado cambió durante la operación. Volvé a consultar.");
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            UPDATE monitor_state SET
                state = $state,
                outage_started_utc = $outage,
                last_scan_utc = $scan,
                last_check_utc = $check,
                last_daily_report_utc = $daily,
                last_check_summary = $summary,
                previous_power_scheme_guid = $prevPower,
                outage_acknowledged_utc = $ackUtc,
                outage_acknowledged_by = $ackBy,
                last_push_alert_utc = $lastPush,
                last_email_alert_utc = $lastEmail,
                push_alert_count = $pushCount,
                email_alert_count = $emailCount,
                last_recovery_utc = $lastRecovery
            WHERE id = 1;
            """;
        cmd.Parameters.AddWithValue("$state", (int)state.State);
        cmd.Parameters.AddWithValue("$outage", state.OutageStartedUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$scan", state.LastScanUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$check", state.LastCheckUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$daily", state.LastDailyReportUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$summary", (object?)state.LastCheckSummary ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$prevPower", (object?)state.PreviousPowerSchemeGuid ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ackUtc", state.OutageAcknowledgedUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$ackBy", (object?)state.OutageAcknowledgedBy ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$lastPush", state.LastPushAlertUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$lastEmail", state.LastEmailAlertUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$pushCount", state.PushAlertCount);
        cmd.Parameters.AddWithValue("$emailCount", state.EmailAlertCount);
        cmd.Parameters.AddWithValue("$lastRecovery", state.LastRecoveryUtc?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);

        await cmd.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
