using Microsoft.Data.Sqlite;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqliteDatabaseInitializer
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqliteDatabaseInitializer(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS devices (
                id TEXT PRIMARY KEY,
                ip_address TEXT NOT NULL,
                mac_address TEXT NULL,
                hostname TEXT NULL,
                preferred_tcp_port INTEGER NULL,
                status INTEGER NOT NULL,
                exclusion_reason TEXT NULL,
                reliability_score REAL NOT NULL,
                total_probes INTEGER NOT NULL,
                successful_probes INTEGER NOT NULL,
                consecutive_failures INTEGER NOT NULL,
                last_probe_up INTEGER NOT NULL,
                last_rtt_ms INTEGER NULL,
                last_probe_detail TEXT NULL,
                first_seen_utc TEXT NOT NULL,
                last_seen_utc TEXT NOT NULL,
                last_checked_utc TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                timestamp_utc TEXT NOT NULL,
                event_type TEXT NOT NULL,
                severity TEXT NOT NULL,
                message TEXT NOT NULL,
                details TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_events_timestamp ON events(timestamp_utc DESC);

            CREATE TABLE IF NOT EXISTS monitor_state (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                state INTEGER NOT NULL,
                outage_started_utc TEXT NULL,
                last_scan_utc TEXT NULL,
                last_check_utc TEXT NULL,
                last_daily_report_utc TEXT NULL,
                last_check_summary TEXT NULL,
                previous_power_scheme_guid TEXT NULL
            );

            INSERT OR IGNORE INTO monitor_state (id, state) VALUES (1, 0);

            CREATE TABLE IF NOT EXISTS push_subscriptions (
                endpoint TEXT PRIMARY KEY,
                p256dh TEXT NOT NULL,
                auth TEXT NOT NULL,
                device_label TEXT NULL,
                created_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS app_secrets (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;

        await cmd.ExecuteNonQueryAsync(cancellationToken);

        // Safe schema migrations for existing DBs
        string[] migrations =
        [
            "ALTER TABLE monitor_state ADD COLUMN previous_power_scheme_guid TEXT NULL;",
            "ALTER TABLE monitor_state ADD COLUMN outage_acknowledged_utc TEXT NULL;",
            "ALTER TABLE monitor_state ADD COLUMN outage_acknowledged_by TEXT NULL;",
            "ALTER TABLE monitor_state ADD COLUMN last_push_alert_utc TEXT NULL;",
            "ALTER TABLE monitor_state ADD COLUMN last_email_alert_utc TEXT NULL;",
            "ALTER TABLE monitor_state ADD COLUMN push_alert_count INTEGER NOT NULL DEFAULT 0;",
            "ALTER TABLE monitor_state ADD COLUMN email_alert_count INTEGER NOT NULL DEFAULT 0;",
            "ALTER TABLE monitor_state ADD COLUMN last_recovery_utc TEXT NULL;"
        ];

        foreach (var sql in migrations)
        {
            try
            {
                await using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = sql;
                await alterCmd.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (SqliteException)
            {
                // Column already exists
            }
        }
    }
}
