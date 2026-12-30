namespace DetectorIot.Tray;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "DetectorIot.Tray.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            return;
        }

        ApplicationConfiguration.Initialize();

        var serviceUrl = args.Length > 0 && Uri.TryCreate(args[0], UriKind.Absolute, out _)
            ? args[0]
            : Environment.GetEnvironmentVariable("DETECTOR_IOT_URL") ?? "http://127.0.0.1:5055";

        Application.Run(new TrayApplicationContext(serviceUrl));
    }
}
