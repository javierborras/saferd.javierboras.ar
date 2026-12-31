using System.Diagnostics;
using System.ServiceProcess;

namespace PortWatch.Setup;

internal sealed class WindowsServiceInstaller
{
    public const string ServiceName = "SafeRD";

    public (bool Exists, bool Running) GetStatus()
    {
        using var controller = TryGetController();
        return (controller is not null, controller?.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending);
    }

    public void StopIfRunning()
    {
        using var controller = TryGetController();
        if (controller is null)
        {
            return;
        }

        if (controller.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
        {
            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
        }
    }

    public void InstallOrUpdate(string exePath)
    {
        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException("No se encontró el ejecutable del servicio.", exePath);
        }

        var binPath = $"\"\\\"{exePath}\\\"\"";
        if (TryGetController() is null)
        {
            RunSc($"create {ServiceName} binPath= {binPath} start= auto obj= \"NT AUTHORITY\\LocalService\" DisplayName= \"SafeRD\"");
        }
        else
        {
            RunSc($"config {ServiceName} binPath= {binPath} start= auto obj= \"NT AUTHORITY\\LocalService\"");
        }

        RunSc($"description {ServiceName} \"Monitoreo de disponibilidad y puertos.\"");
        RunSc($"failure {ServiceName} reset= 86400 actions= restart/5000/restart/15000/restart/60000");
    }

    public void Start()
    {
        using var controller = TryGetController()
            ?? throw new InvalidOperationException("El servicio SafeRD no quedó registrado.");
        if (controller.Status != ServiceControllerStatus.Running)
        {
            controller.Start();
            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
        }
    }

    public void Uninstall()
    {
        StopIfRunning();
        if (TryGetController() is not null)
        {
            RunSc($"delete {ServiceName}");
        }
    }

    private static ServiceController? TryGetController()
    {
        return ServiceController.GetServices()
            .FirstOrDefault(s => string.Equals(s.ServiceName, ServiceName, StringComparison.OrdinalIgnoreCase));
    }

    private static void RunSc(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "sc.exe",
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("No se pudo ejecutar sc.exe.");

        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            var error = process.StandardError.ReadToEnd() + process.StandardOutput.ReadToEnd();
            throw new InvalidOperationException($"sc.exe {arguments} falló ({process.ExitCode}): {error}");
        }
    }
}
