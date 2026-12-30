namespace PortWatch.Setup;

internal sealed class InstallPaths
{
    public string InstallDir { get; }
    public string ServiceDir { get; }
    public string ServiceExe { get; }
    public string PayloadDir { get; }

    public InstallPaths(string installDir, string payloadDir)
    {
        InstallDir = installDir;
        ServiceDir = Path.Combine(installDir, "service");
        ServiceExe = Path.Combine(ServiceDir, "PortWatch.Service.exe");
        PayloadDir = payloadDir;
    }

    public static InstallPaths Resolve(string[] args)
    {
        var installDir = GetArg(args, "--install-dir") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "PortWatch");

        var payloadDir = GetArg(args, "--payload") ?? Path.Combine(AppContext.BaseDirectory, "payload");
        return new InstallPaths(installDir, payloadDir);
    }

    private static string? GetArg(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
