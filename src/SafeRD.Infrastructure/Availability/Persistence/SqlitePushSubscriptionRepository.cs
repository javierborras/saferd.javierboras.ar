using System.Globalization;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Infrastructure.Persistence;

public sealed class SqlitePushSubscriptionRepository : IPushSubscriptionRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SqlitePushSubscriptionRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<PushSubscriptionRecord>> GetAllAsync(CancellationToken cancellationToken)
    {
        var list = new List<PushSubscriptionRecord>();
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT endpoint, p256dh, auth, device_label, created_utc FROM push_subscriptions ORDER BY created_utc DESC;";

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new PushSubscriptionRecord(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture)));
        }

        return list;
    }

    public async Task UpsertAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO push_subscriptions (endpoint, p256dh, auth, device_label, created_utc)
            VALUES ($ep, $p256dh, $auth, $label, $created)
            ON CONFLICT(endpoint) DO UPDATE SET
                p256dh = excluded.p256dh,
                auth = excluded.auth,
                device_label = COALESCE(excluded.device_label, push_subscriptions.device_label);
            """;
        cmd.Parameters.AddWithValue("$ep", subscription.Endpoint);
        cmd.Parameters.AddWithValue("$p256dh", subscription.P256dh);
        cmd.Parameters.AddWithValue("$auth", subscription.Auth);
        cmd.Parameters.AddWithValue("$label", (object?)subscription.DeviceLabel ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created", subscription.CreatedUtc.ToString("O", CultureInfo.InvariantCulture));

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteByEndpointAsync(string endpoint, CancellationToken cancellationToken)
    {
        await using var conn = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM push_subscriptions WHERE endpoint = $ep;";
        cmd.Parameters.AddWithValue("$ep", endpoint);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
