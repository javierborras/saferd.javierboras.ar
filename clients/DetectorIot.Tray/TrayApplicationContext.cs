using System.Diagnostics;

namespace DetectorIot.Tray;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly ServiceStatusClient _client;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusMenuItem;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly Icon _iconOnline;
    private readonly Icon _iconWarning;
    private readonly Icon _iconOutage;
    private readonly Icon _iconOffline;
    private string? _lastState;
    private bool _pollRunning;

    public TrayApplicationContext(string serviceUrl)
    {
        _client = new ServiceStatusClient(serviceUrl);

        _iconOnline = IconFactory.CreateStatusIcon(Color.FromArgb(16, 185, 129));
        _iconWarning = IconFactory.CreateStatusIcon(Color.FromArgb(245, 158, 11));
        _iconOutage = IconFactory.CreateStatusIcon(Color.FromArgb(239, 68, 68));
        _iconOffline = IconFactory.CreateStatusIcon(Color.FromArgb(100, 116, 139));

        _statusMenuItem = new ToolStripMenuItem("Estado: Conectando...") { Enabled = false };

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Abrir Dashboard IoT", null, (_, _) => OpenDashboard());
        menu.Items.Add("Forzar Escaneo LAN ahora", null, async (_, _) => await ForceScanAsync());
        menu.Items.Add("Forzar Chequeo Cascada ahora", null, async (_, _) => await ForceCheckAsync());
        menu.Items.Add("Enviar Reporte Diario por Email", null, async (_, _) => await SendDailyReportAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => ExitThread());

        _notifyIcon = new NotifyIcon
        {
            Icon = _iconOffline,
            Text = "Detector IoT — Conectando...",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenDashboard();

        _pollTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        _pollTimer.Tick += async (_, _) => await RefreshStatusAsync();
        _pollTimer.Start();

        _ = RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        if (_pollRunning) return;
        _pollRunning = true;
        try
        {
            var status = await _client.GetStatusAsync(CancellationToken.None);
            if (status is null)
            {
                _notifyIcon.Icon = _iconOffline;
                _notifyIcon.Text = "Detector IoT — Servicio apagado";
                _statusMenuItem.Text = "Estado: Servicio sin respuesta";
                return;
            }

            _notifyIcon.Icon = status.State switch
            {
                "Online" when status.IsHealthy => _iconOnline,
                "Outage" => _iconOutage,
                "NetworkDown" => _iconOffline,
                _ => _iconWarning
            };

            var shortText = $"Detector IoT: {status.State} ({status.ActiveCanaries} canarios)";
            _notifyIcon.Text = shortText.Length > 63 ? shortText[..63] : shortText;
            _statusMenuItem.Text = $"Salud: {status.HealthLabel} ({status.ActiveCanaries} canarios, K={status.EffectiveThresholdK})";

            if (_lastState is not null && _lastState != status.State)
            {
                if (status.State == "Outage")
                {
                    _notifyIcon.ShowBalloonTip(8000, "Detector IoT — CORTE DE LUZ", status.LastCheckSummary ?? "Corte detectado.", ToolTipIcon.Error);
                }
                else if (_lastState == "Outage" && status.State == "Online")
                {
                    _notifyIcon.ShowBalloonTip(6000, "Detector IoT — Volvió la luz", status.LastCheckSummary ?? "Energía recuperada.", ToolTipIcon.Info);
                }
            }

            _lastState = status.State;
        }
        finally
        {
            _pollRunning = false;
        }
    }

    private void OpenDashboard()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _client.BaseUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _notifyIcon.ShowBalloonTip(4000, "Detector IoT", $"No se pudo abrir el dashboard: {ex.Message}", ToolTipIcon.Warning);
        }
    }

    private async Task ForceScanAsync()
    {
        _notifyIcon.ShowBalloonTip(3000, "Detector IoT", "Iniciando escaneo LAN de canarios...", ToolTipIcon.Info);
        var ok = await _client.TriggerScanAsync(CancellationToken.None);
        _notifyIcon.ShowBalloonTip(4000, "Detector IoT", ok ? "Escaneo LAN completado." : "No se pudo contactar al servicio.", ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
        await RefreshStatusAsync();
    }

    private async Task ForceCheckAsync()
    {
        var ok = await _client.TriggerCheckAsync(CancellationToken.None);
        _notifyIcon.ShowBalloonTip(4000, "Detector IoT", ok ? "Chequeo en cascada completado." : "No se pudo contactar al servicio.", ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
        await RefreshStatusAsync();
    }

    private async Task SendDailyReportAsync()
    {
        var ok = await _client.TriggerDailyReportAsync(CancellationToken.None);
        _notifyIcon.ShowBalloonTip(4000, "Detector IoT", ok ? "Reporte diario enviado por email." : "No se pudo enviar el reporte.", ok ? ToolTipIcon.Info : ToolTipIcon.Warning);
    }

    protected override void ExitThreadCore()
    {
        _pollTimer.Stop();
        _pollTimer.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _iconOnline.Dispose();
        _iconWarning.Dispose();
        _iconOutage.Dispose();
        _iconOffline.Dispose();
        _client.Dispose();
        base.ExitThreadCore();
    }
}
