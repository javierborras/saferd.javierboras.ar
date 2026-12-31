using PortWatch.Setup;

var uninstall = args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
var paths = InstallPaths.Resolve(args);
var services = new WindowsServiceInstaller();

try
{
    using var installLock = new Mutex(false, @"Global\SafeRD-Setup");
    if (!installLock.WaitOne(0)) throw new InvalidOperationException("Ya hay una instalación en curso.");
    if (uninstall)
    {
        Console.WriteLine("Desinstalando SafeRD...");
        services.Uninstall();
        Console.WriteLine("Servicio eliminado. Los binarios quedan en: " + paths.InstallDir);
        return 0;
    }

    Console.WriteLine("=== Instalando SafeRD ===");
    Console.WriteLine("Este instalador no toca firewall, router, Cloudflare ni VPN.");

    if (!Directory.Exists(paths.PayloadDir))
    {
        throw new DirectoryNotFoundException(
            $"No está la carpeta payload: {paths.PayloadDir}. Ejecutá primero scripts\\build-installer.ps1.");
    }

    Console.WriteLine("1/6 Deteniendo servicio previo si existe...");
    var legacy = System.ServiceProcess.ServiceController.GetServices()
        .Where(x => x.ServiceName is "PortWatchService" or "DetectorIotService");
    if (legacy.Any(x => x.Status != System.ServiceProcess.ServiceControllerStatus.Stopped ||
                        x.StartType == System.ServiceProcess.ServiceStartMode.Automatic))
        throw new InvalidOperationException("Detener los servicios anteriores y quitar el inicio automático antes del corte.");
    var previous = services.GetStatus();
    if (previous.Exists && !File.Exists(paths.ServiceExe))
        throw new InvalidOperationException("La instalación registrada requiere recuperar su directorio original.");
    Directory.CreateDirectory(paths.InstallDir);
    var stage = Path.Combine(paths.InstallDir, "stage-" + Guid.NewGuid().ToString("N"));
    CopyDirectory(paths.PayloadDir, stage);
    if (!File.Exists(Path.Combine(stage, Path.GetFileName(paths.ServiceExe))))
        throw new InvalidDataException("Publicación incompleta.");

    var swap = new PublicationSwap(paths.ServiceDir, stage);
    services.StopIfRunning();
    try
    {
        var oldData = Path.Combine(paths.ServiceDir, "data");
        if (Directory.Exists(oldData)) CopyDirectory(oldData, Path.Combine(stage, "data"));
        var oldConfig = Path.Combine(paths.ServiceDir, "appsettings.Local.json");
        if (File.Exists(oldConfig)) File.Copy(oldConfig, Path.Combine(stage, "appsettings.Local.json"), true);
        var data = Directory.CreateDirectory(Path.Combine(stage, "data"));
        var acl = data.GetAccessControl();
        acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.LocalServiceSid, null),
            System.Security.AccessControl.FileSystemRights.Modify,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
        data.SetAccessControl(acl);
        swap.Activate();

        Console.WriteLine("3/6 Registrando Windows Service...");
        if (!previous.Exists) services.InstallOrUpdate(paths.ServiceExe);

        Console.WriteLine("4/6 Iniciando servicio...");
        services.Start();

        Console.WriteLine("5/6 Verificando API local en http://127.0.0.1:5056 ...");
        var portWatchOk = await WaitForAsync(() => DetectorIotProbe.PortWatchIsReachableAsync(CancellationToken.None));
        if (!portWatchOk)
        {
            throw new InvalidOperationException("El servicio arrancó, pero /api/status no respondió.");
        }

        Console.WriteLine("6/6 Buscando Detector IoT en http://127.0.0.1:5055 ...");
        var detectorOk = await DetectorIotProbe.IsReachableAsync(CancellationToken.None);
        if (!detectorOk) throw new InvalidOperationException("Panel de SafeRD inaccesible.");

    }
    catch
    {
        services.StopIfRunning();
        swap.Restore();
        if (!previous.Exists) services.Uninstall();
        else if (previous.Running) services.Start();
        throw;
    }

    Console.WriteLine();
    Console.WriteLine("Instalación completa.");
    Console.WriteLine("  Servicio : SafeRD");
    Console.WriteLine("  API local: http://127.0.0.1:5056/api/status");
    Console.WriteLine("  Dashboard: http://127.0.0.1:5055");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR: " + ex.Message);
    return 1;
}

static void CopyDirectory(string source, string destination)
{
    Directory.CreateDirectory(destination);
    foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
    {
        Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
    }

    foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(destination, Path.GetRelativePath(source, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target, overwrite: true);
    }
}

static async Task<bool> WaitForAsync(Func<Task<bool>> probe)
{
    for (var i = 0; i < 10; i++)
    {
        if (await probe())
        {
            return true;
        }

        await Task.Delay(1000);
    }

    return false;
}
