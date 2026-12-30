using PortWatch.Setup;

var uninstall = args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
var paths = InstallPaths.Resolve(args);
var services = new WindowsServiceInstaller();

try
{
    if (uninstall)
    {
        Console.WriteLine("Desinstalando Port Watch...");
        services.Uninstall();
        Console.WriteLine("Servicio eliminado. Los binarios quedan en: " + paths.InstallDir);
        return 0;
    }

    Console.WriteLine("=== Instalando Port Watch ===");
    Console.WriteLine("Este instalador no toca firewall, router, Cloudflare ni VPN.");

    if (!Directory.Exists(paths.PayloadDir))
    {
        throw new DirectoryNotFoundException(
            $"No está la carpeta payload: {paths.PayloadDir}. Ejecutá primero scripts\\build-installer.ps1.");
    }

    Console.WriteLine("1/6 Deteniendo servicio previo si existe...");
    services.StopIfRunning();

    Console.WriteLine("2/6 Copiando archivos a " + paths.ServiceDir);
    CopyDirectory(paths.PayloadDir, paths.ServiceDir);

    Console.WriteLine("3/6 Registrando Windows Service...");
    services.InstallOrUpdate(paths.ServiceExe);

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
    Console.WriteLine(detectorOk
        ? "Detector IoT encontrado. Los eventos de puertos se van a publicar ahí."
        : "Detector IoT no está corriendo. Port Watch igual vigila y guarda eventos locales.");

    Console.WriteLine();
    Console.WriteLine("Instalación completa.");
    Console.WriteLine("  Servicio : PortWatchService");
    Console.WriteLine("  API local: http://127.0.0.1:5056/api/status");
    Console.WriteLine("  Dashboard: http://127.0.0.1:5055  (si Detector IoT está instalado)");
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
        Directory.CreateDirectory(directory.Replace(source, destination));
    }

    foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
    {
        var target = file.Replace(source, destination);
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
