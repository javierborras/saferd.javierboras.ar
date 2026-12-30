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
    private WatchdogState? _state;

    public WatchdogStateStore(IWebHostEnvironment env, IOptions<WatchdogOptions> options)
    {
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
        if (_state is not null)
            return _state;

        try
        {
            if (File.Exists(_filePath))
            {
                await using var fs = File.OpenRead(_filePath);
                _state = await JsonSerializer.DeserializeAsync<WatchdogState>(fs, JsonOptions, ct) ?? new WatchdogState();
                return _state;
            }
        }
        catch
        {
            // Fall through to clean state if corrupted
        }

        _state = new WatchdogState();
        return _state;
    }

    private async Task SaveUnsafeAsync(WatchdogState state, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = _filePath + ".tmp";
        await using (var fs = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(fs, state, JsonOptions, ct);
        }
        File.Move(tempPath, _filePath, overwrite: true);
    }
}
