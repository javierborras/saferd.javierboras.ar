using System.Diagnostics;
using System.Text.RegularExpressions;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Power;

public sealed partial class WindowsPowerPolicyManager : IPowerPolicyManager
{
    private readonly IOptionsMonitor<MonitorOptions> _options;
    private readonly ILogger<WindowsPowerPolicyManager> _logger;

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*(?:\(([^)]+)\))?", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SchemeRegex();

    public WindowsPowerPolicyManager(
        IOptionsMonitor<MonitorOptions> options,
        ILogger<WindowsPowerPolicyManager> logger)
    {
        _options = options;
        _logger = logger;
    }

    public bool IsEnabled => _options.CurrentValue.AutoPowerSaverOnOutage;

    public async Task<(string? SchemeGuid, string? SchemeName)> GetActiveSchemeAsync(CancellationToken cancellationToken)
    {
        var (exitCode, stdout, _) = await RunPowerCfgAsync("/getactivescheme", cancellationToken);
        if (exitCode != 0)
            return (null, null);

        var match = SchemeRegex().Match(stdout);
        if (!match.Success)
            return (null, null);

        return (match.Groups[1].Value.ToLowerInvariant(), match.Groups[2].Success ? match.Groups[2].Value.Trim() : null);
    }

    public async Task<PowerPolicyActionResult> SwitchToPowerSaverAsync(CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        if (!opts.AutoPowerSaverOnOutage)
        {
            return new PowerPolicyActionResult(true, false, null, null, "Cambio automático a Power saver deshabilitado.");
        }

        var targetGuid = opts.PowerSaverSchemeGuid.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(targetGuid))
        {
            return new PowerPolicyActionResult(false, false, null, null, "PowerSaverSchemeGuid no configurado.");
        }

        var (currentGuid, currentName) = await GetActiveSchemeAsync(cancellationToken);
        if (string.Equals(currentGuid, targetGuid, StringComparison.OrdinalIgnoreCase))
        {
            return new PowerPolicyActionResult(true, false, currentGuid, currentGuid, $"El equipo ya estaba en Power saver ({currentName ?? targetGuid}).");
        }

        var (exitCode, _, stderr) = await RunPowerCfgAsync($"/setactive {targetGuid}", cancellationToken);
        if (exitCode != 0)
        {
            var err = $"No se pudo activar Power saver ({targetGuid}): {stderr.Trim()}";
            _logger.LogWarning(err);
            return new PowerPolicyActionResult(false, false, currentGuid, currentGuid, err);
        }

        var msg = $"Plan de energía cambiado a Power saver ({targetGuid}). Plan anterior guardado: {currentName ?? currentGuid ?? "desconocido"}.";
        _logger.LogInformation(msg);
        return new PowerPolicyActionResult(true, true, currentGuid, targetGuid, msg);
    }

    private const string WindowsBalancedSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

    public async Task<PowerPolicyActionResult> RestorePreviousSchemeAsync(string? previousSchemeGuid, CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        if (!opts.AutoPowerSaverOnOutage)
        {
            return new PowerPolicyActionResult(true, false, null, null, "Cambio automático de energía deshabilitado.");
        }

        var powerSaverGuid = opts.PowerSaverSchemeGuid?.Trim().ToLowerInvariant();
        var prevCandidate = previousSchemeGuid?.Trim().ToLowerInvariant();
        var defaultCandidate = opts.DefaultNormalSchemeGuid?.Trim().ToLowerInvariant();

        string targetGuid;
        if (!string.IsNullOrWhiteSpace(prevCandidate) && !string.Equals(prevCandidate, powerSaverGuid, StringComparison.OrdinalIgnoreCase))
        {
            targetGuid = prevCandidate;
        }
        else if (!string.IsNullOrWhiteSpace(defaultCandidate) && !string.Equals(defaultCandidate, powerSaverGuid, StringComparison.OrdinalIgnoreCase))
        {
            targetGuid = defaultCandidate;
        }
        else
        {
            targetGuid = WindowsBalancedSchemeGuid;
        }

        var (currentGuid, _) = await GetActiveSchemeAsync(cancellationToken);
        if (string.Equals(currentGuid, targetGuid, StringComparison.OrdinalIgnoreCase))
        {
            return new PowerPolicyActionResult(true, false, currentGuid, currentGuid, $"El plan de energía ya estaba en {targetGuid}.");
        }

        var (exitCode, _, stderr) = await RunPowerCfgAsync($"/setactive {targetGuid}", cancellationToken);
        if (exitCode != 0)
        {
            var err = $"No se pudo restaurar el plan de energía ({targetGuid}): {stderr.Trim()}";
            _logger.LogWarning(err);
            return new PowerPolicyActionResult(false, false, currentGuid, currentGuid, err);
        }

        var (_, restoredName) = await GetActiveSchemeAsync(cancellationToken);
        var msg = $"Plan de energía restaurado a {restoredName ?? targetGuid} ({targetGuid}).";
        _logger.LogInformation(msg);
        return new PowerPolicyActionResult(true, true, currentGuid, targetGuid, msg);
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunPowerCfgAsync(string arguments, CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "powercfg",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            return (process.ExitCode, await stdoutTask, await stderrTask);
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }
}
