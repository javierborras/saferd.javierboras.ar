using DetectorIot.CloudWatchdog.Configuration;
using DetectorIot.CloudWatchdog.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Text.Json;

public class WatchdogStorageTests
{
    [Fact]
    public async Task PreservesCorruptStateAndProtectsSuccessfulWrites()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "test.json");
            var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
            var store = new WatchdogStateStore(builder.Environment,
                Options.Create(new WatchdogOptions { StateFilePath = path }), new EphemeralDataProtectionProvider());
            Assert.Equal(1, await store.ReadAsync(_ => 1, default));
            await File.WriteAllTextAsync(path, "bad json");
            await Assert.ThrowsAsync<JsonException>(() => store.MutateAsync(_ => 1, default));
            Assert.Equal("bad json", await File.ReadAllTextAsync(path));
            await File.WriteAllTextAsync(path, "{}");
            using var cancelled = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.MutateAsync(_ => { cancelled.Cancel(); return 1; }, cancelled.Token));
            Assert.Equal("{}", await File.ReadAllTextAsync(path));
            await store.MutateAsync(_ => 1, default);
            Assert.StartsWith("protected:v1:", await File.ReadAllTextAsync(path));
            Assert.Equal(1, await store.ReadAsync(_ => 1, default));
        }
        finally { folder.Delete(true); }
    }
}
