using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using DetectorIot.CloudWatchdog.Configuration;
using DetectorIot.CloudWatchdog.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.CloudWatchdog.Services;

public sealed class WatchdogStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _filePath;
    private readonly IDataProtector _protector;

    public WatchdogStateStore(IWebHostEnvironment env, IOptions<WatchdogOptions> options, IDataProtectionProvider protection)
    {
        _protector = protection.CreateProtector("SafeRD.WatchdogState.v1");
        var configured = options.Value.StateFilePath;
        _filePath = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(env.ContentRootPath, configured);
    }

    public async Task<T> ReadAsync<T>(Func<WatchdogState, T> reader, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var state = await LoadUnsafeAsync(ct);
            return reader(state);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<T> MutateAsync<T>(Func<WatchdogState, T> mutator, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var state = await LoadUnsafeAsync(ct);
            var result = mutator(state);
            await SaveUnsafeAsync(state, ct);
            return result;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<WatchdogState> LoadUnsafeAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string stored;
        try { stored = await File.ReadAllTextAsync(_filePath, ct); }
        catch (FileNotFoundException) { return new WatchdogState(); }
        catch (DirectoryNotFoundException) { return new WatchdogState(); }

        const string prefix = "protected:v1:";
        var json = stored.StartsWith(prefix, StringComparison.Ordinal)
            ? _protector.Unprotect(stored[prefix.Length..]) : stored;
        return JsonSerializer.Deserialize<WatchdogState>(json, JsonOptions)
            ?? throw new JsonException("Estado del watchdog vacío.");
    }

    private async Task SaveUnsafeAsync(WatchdogState state, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var json = JsonSerializer.Serialize(state, JsonOptions);
            await File.WriteAllTextAsync(tempPath, "protected:v1:" + _protector.Protect(json), ct);
            ct.ThrowIfCancellationRequested();
            File.Move(tempPath, _filePath, overwrite: true);
        }
        finally { File.Delete(tempPath); }
    }
}
