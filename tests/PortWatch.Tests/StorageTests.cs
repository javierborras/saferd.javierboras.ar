using DetectorIot.Service.Configuration;
using DetectorIot.Service.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using PortWatch.Infrastructure.Persistence;

public class StorageTests
{
    [Fact]
    public async Task RejectsAnOverlappingWriteWithoutLosingTheFirstChange()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var factory = new SqliteConnectionFactory(Options.Create(
                new MonitorOptions { DatabasePath = Path.Combine(dir.FullName, "state.db") }));
            await new SqliteDatabaseInitializer(factory).InitializeAsync(default);
            var first = new SqliteStateRepository(factory);
            var second = new SqliteStateRepository(factory);
            var baseline = await first.GetAsync(default);
            var stale = await second.GetAsync(default);
            var updated = baseline with { OutageAcknowledgedUtc = DateTimeOffset.UtcNow };
            await first.SaveAsync(baseline, updated, default);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => second.SaveAsync(stale, stale with { LastScanUtc = DateTimeOffset.UtcNow }, default));
            Assert.Equal(updated, await second.GetAsync(default));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            dir.Delete(true);
        }
    }

    [Fact]
    public async Task BothSchemasCanBeReopenedAndRestoredIndependently()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var ports = Path.Combine(dir.FullName, "ports.db");
            var devices = Path.Combine(dir.FullName, "devices.db");
            var store = new SqlitePortWatchStore(Options.Create(new PortWatch.Application.PortWatchOptions { DatabasePath = ports }));
            var factory = new SqliteConnectionFactory(Options.Create(new MonitorOptions { DatabasePath = devices }));
            var initializer = new SqliteDatabaseInitializer(factory);
            for (var pass = 0; pass < 2; pass++)
            {
                await store.InitializeAsync(default);
                await initializer.InitializeAsync(default);
            }
            foreach (var path in new[] { ports, devices })
            {
                using var db = new SqliteConnection($"Data Source={path};Pooling=False");
                using var backup = new SqliteConnection("Data Source=:memory:");
                db.Open();
                backup.Open();
                using var sql = db.CreateCommand();
                sql.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='snapshot'";
                Assert.Equal(path == ports ? 1L : 0L, sql.ExecuteScalar());
                db.BackupDatabase(backup);
                sql.CommandText = "CREATE TABLE after_backup(id INTEGER)";
                sql.ExecuteNonQuery();
                backup.BackupDatabase(db);
                sql.CommandText = "SELECT count(*) FROM sqlite_master WHERE name='after_backup'";
                Assert.Equal(0L, sql.ExecuteScalar());
                sql.CommandText = "PRAGMA integrity_check";
                Assert.Equal("ok", sql.ExecuteScalar());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            dir.Delete(true);
        }
    }
}
