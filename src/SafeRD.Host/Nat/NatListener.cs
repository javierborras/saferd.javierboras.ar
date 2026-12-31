using Deco.Tmp;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Server.Kestrel.Https;

internal sealed class NatListener(ILogger<NatListener> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await ListenAsync(stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception error) { logger.LogError("NAT detenido ({Type})", error.GetType().Name); }
    }

    internal static async Task ListenAsync(CancellationToken stoppingToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddEnvironmentVariables();
        if (builder.Configuration.GetSection("Kestrel:Endpoints").Exists()) throw new InvalidOperationException("Listeners adicionales no permitidos");
        var config = builder.Configuration;
        string Required(string key) => !string.IsNullOrWhiteSpace(config[key]) ? config[key]! : throw new InvalidOperationException("Falta " + key);
        string Fingerprint(string key) => Convert.ToHexString(Convert.FromHexString(Required(key).Trim())) is { Length: 64 } s ? s : throw new InvalidDataException(key);
        var admin = Fingerprint("AdminSha256");
        var client = Fingerprint("ReaderSha256");
        if (admin == client) throw new InvalidOperationException("Usar certificados distintos");
        var origin = new Uri(Required("PublicOrigin"));
        if (origin.Scheme != "https" || origin.AbsolutePath != "/" || origin.UserInfo != "") throw new InvalidOperationException("Origen HTTPS inválido");
        using var server = X509CertificateLoader.LoadPkcs12FromFile(Required("ServerPfx"), config["ServerPassword"], X509KeyStorageFlags.DefaultKeySet);
        bool Allowed(X509Certificate2 cert) => cert.NotBefore <= DateTime.Now && cert.NotAfter > DateTime.Now &&
            (cert.GetCertHashString(HashAlgorithmName.SHA256) == admin || cert.GetCertHashString(HashAlgorithmName.SHA256) == client);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Listen(IPAddress.Parse(config["BindAddress"] ?? "127.0.0.1"), origin.Port, o => o.UseHttps(t =>
            {
                t.ServerCertificate = server;
                t.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
                t.ClientCertificateValidation = (cert, _, _) => Allowed(cert);
            }));
        });
        var demo = config.GetValue<bool>("Simulation");
        var enabled = config.GetValue<bool>("EnableRotation");
        var minutes = config.GetValue("IntervalMinutes", 1440);
        if (minutes < 5 || minutes > 525600) throw new InvalidOperationException("Intervalo entre 5 y 525600 minutos");
        var destination = demo ? "192.0.2.1" : Required("RdpLanIp");
        using var real = demo ? null : new NatClient(Required("Router"), Fingerprint("DecoSha256"), Required("DecoEmail"), Required("DecoPassword"));
        var journal = enabled && !demo ? new FileRotationJournal(Path.GetFullPath(Required("RotationJournalPath"))) : null;
        var rotation = new Rotation((INatClient?)real ?? new Simulation(destination), destination, config["RuleName"] ?? "RDP", config.GetValue("Low", 49152), config.GetValue("High", 65535), journal: journal);
        await using var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            var cert = ctx.Connection.ClientCertificate;
            if (!ctx.Request.IsHttps || cert == null || !Allowed(cert) ||
               !string.Equals(ctx.Request.Host.Host, origin.Host, StringComparison.OrdinalIgnoreCase) ||
               (ctx.Request.Host.Port ?? 443) != origin.Port ||
               (ctx.Request.Path != SafeRD.PortFeed.Path && cert.GetCertHashString(HashAlgorithmName.SHA256) != admin))
            {
                ctx.Response.StatusCode = 403; return;
            }
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            await next();
        });
        app.MapGet(SafeRD.PortFeed.Path, async (int? known, CancellationToken ct) =>
        {
            for (int i = 0; i < SafeRD.PortFeed.WaitMilliseconds / 250 && known > 0 && rotation.Current == known; i++) await Task.Delay(250, ct);
            int port = rotation.Current;
            return port == 0 ? Results.StatusCode(503) : Results.Text(port.ToString(System.Globalization.CultureInfo.InvariantCulture), "text/plain");
        });
        app.MapGet("/status", () => Results.Json(new { port = rotation.Current, rotation.VerifiedAt, rotation.Suspended, rotation.LastError, enabled, minutes, demo }));
        long nextDue = Environment.TickCount64 + minutes * 60000L;
        app.MapPost("/rotate", async (HttpContext ctx, int expected) =>
        {
            if (!enabled || ctx.Request.Headers["X-Deco-Action"] != "rotate" ||
               ctx.Request.Headers.Origin != origin.GetLeftPart(UriPartial.Authority)) return Results.StatusCode(403);
            try
            {
                var next = await rotation.RefreshAsync(true, expected);
                Interlocked.Exchange(ref nextDue, Environment.TickCount64 + minutes * 60000L);
                return Results.Ok(next);
            }
            catch { return Results.Conflict(); }
        });
        app.MapGet("/", () => Results.Content(Dashboard.Html, "text/html; charset=utf-8"));
        app.MapGet("/app.js", () => Results.Text(Dashboard.Script, "text/javascript"));
        await rotation.RefreshAsync();
        var token = app.Lifetime.ApplicationStopping;
        async Task Monitor()
        {

            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(45), token);
                var observed = rotation.Current;
                var change = enabled && !rotation.Suspended && rotation.Current != 0 && Environment.TickCount64 >= Interlocked.Read(ref nextDue);
                try
                {
                    await rotation.RefreshAsync(change, change ? observed : null, token);
                }
                catch (Exception ex)
                {
                    app.Logger.LogWarning("Lectura o rotación fallida: {Kind}", ex.GetType().Name);
                    if (ex.Message == "Login rechazado") { app.Lifetime.StopApplication(); return; }
                }
                if (change) Interlocked.Exchange(ref nextDue, Environment.TickCount64 + minutes * 60000L);
            }
        }
        var watcher = Monitor();
        await app.RunAsync(stoppingToken);
        try { await watcher; } catch (OperationCanceledException) { }

    }
}

sealed class Simulation(string ip) : INatClient
{
    NatRule rule = NatRule.Create("RDP", "all", 49001, ip, 3389) with { Id = "sim" };
    public Task<IReadOnlyList<NatRule>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<NatRule>>([rule]);
    public Task UpdateAsync(NatRule value, CancellationToken ct = default) { rule = value; return Task.CompletedTask; }
}
