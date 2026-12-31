using System.Diagnostics;

namespace SafeRD;

internal static class ProcessExecution
{
    public static void Run(string executable, string arguments, TimeSpan timeout, bool ignoreExitCode = false)
        => RunAsync(executable, arguments, timeout, ignoreExitCode).GetAwaiter().GetResult();

    private static async Task RunAsync(string executable, string arguments, TimeSpan timeout, bool ignoreExitCode)
    {
        using var process = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException($"No se pudo iniciar {executable}.");
        using var deadline = new CancellationTokenSource(timeout);
        var stdout = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var stderr = process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(deadline.Token), stdout, stderr).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            throw new TimeoutException($"{executable} excedió el tiempo de espera.");
        }

        if (process.ExitCode != 0 && !ignoreExitCode)
            throw new InvalidOperationException($"{executable} falló ({process.ExitCode}): {await stderr} {await stdout}");
    }
}
