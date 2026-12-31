using System.Text.Json.Nodes;
using Deco.Tmp;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

static class Checks
{
    sealed class Fake : INatClient
    {
        public NatRule[] Rules = [
            NatRule.Create("HTTPS","tcp",443,"192.0.2.1",443) with{Id="1"},
            NatRule.Create("RDP","all",49001,"192.0.2.1",3389) with{Id="2"},
            NatRule.Create("Range","tcp",50001,"192.0.2.1",80) with{Id="3",ExternalPort="50000-50002"}];
        public int Writes;
        public bool Lost, Drift;
        public Task<IReadOnlyList<NatRule>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<NatRule>>(Rules.ToArray());
        public Task UpdateAsync(NatRule value, CancellationToken ct = default)
        {
            Writes++;
            Rules[1] = value;
            if (Drift) Rules[0] = Rules[0] with { ExternalPort = "444" };
            if (Lost) throw new IOException();
            return Task.CompletedTask;
        }
    }
    static void Assert(bool value) { if (!value) throw new Exception("Fallo de verificación"); }
    static async Task Fails(Func<Task> action)
    {
        try { await action(); } catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException) { return; }
        throw new Exception("Se esperaba rechazo");
    }
    public static async Task Run()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var marker = Path.Combine(folder.FullName, "pending");
            var interruptedRouter = new Fake { Lost = true };
            var rotation = new Rotation(interruptedRouter, "192.0.2.1", journal: new FileRotationJournal(marker));
            await Fails(() => rotation.RefreshAsync(true, 49001));
            var restarted = new Rotation(interruptedRouter, "192.0.2.1", journal: new FileRotationJournal(marker));
            var active = await restarted.RefreshAsync();
            Assert(restarted.Suspended);
            await Fails(() => restarted.RefreshAsync(true, active));
            Assert(interruptedRouter.Writes == 1);
        }
        finally { folder.Delete(true); }

        var calls = new List<ushort>();
        using var client = new NatClient("", "", "", "")
        {
            TestTransport = (op, bytes, ct) =>
            {
                calls.Add(op);
                var json = JsonNode.Parse(bytes)!;
                Assert(json["config_version"]!.GetValue<long>() > 0);
                var p = json["params"];
                if (op == 0x40B0)
                {
                    Assert(p == null);
                    return Task.FromResult("{\"error_code\":0,\"result\":{\"port_forwarding_list\":[{\"port_forwarding_id\":\"4\",\"service_name\":\"UkRQ\",\"service_type\":\"custom\",\"protocol\":\"tcp\",\"external_port\":\"58311\",\"internal_ip\":\"192.0.2.1\",\"internal_port\":\"58311\"}]}}"u8.ToArray());
                }
                if (op == 0x40B1)
                {
                    Assert(p!["port_forwarding_id"] == null && p["service_name"]!.ToString() == "UkRQ" && p["external_port"]!.ToString() == "58311");
                    return Task.FromResult("{\"error_code\":0,\"result\":{\"port_forwarding_id\":\"4\"}}"u8.ToArray());
                }
                Assert(p!["port_forwarding_id"]!.ToString() == "4");
                if (op == 0x40B2) Assert(p["external_port"]!.ToString() == "58312" && p["internal_port"]!.ToString() == "58311");
                else Assert(op == 0x40B3 && p.AsObject().Count == 1);
                return Task.FromResult("{\"error_code\":0}"u8.ToArray());
            }
        };
        var id = await client.AddAsync(NatRule.Create("RDP", "tcp", 58311, "192.0.2.1", 58311));
        var rule = (await client.ListAsync()).Single();
        Assert(rule.Id == id && rule.Name == "RDP");
        await client.UpdateAsync(rule with { ExternalPort = "58312" });
        await client.DeleteAsync(id);
        Assert(calls.SequenceEqual(new ushort[] { 0x40B1, 0x40B0, 0x40B2, 0x40B3 }));
        Console.WriteLine("OK: CRUD C# con transporte simulado y respuestas de referencia");
        var fake = new Fake();
        var r = new Rotation(fake, "192.0.2.1", "RDP", 50000, 50003);
        Assert(await r.RefreshAsync() == 49001);
        Assert(await r.RefreshAsync(true, 49001) == 50003);
        Assert(fake.Rules[1].Protocol == "all" && fake.Rules[1].InternalPort == "3389");
        await Fails(() => r.RefreshAsync(true, 49001));
        await Fails(() => r.RefreshAsync(true, 50003));
        Assert(fake.Writes == 1);
        foreach (bool lost in new[] { true, false })
        {
            fake = new Fake { Lost = lost, Drift = !lost };
            r = new Rotation(fake, "192.0.2.1");
            await Fails(() => r.RefreshAsync(true, 49001));
            Assert(r.Suspended && r.Current == 0);
            await r.RefreshAsync();
            await Fails(() => r.RefreshAsync(true, r.Current));
            Assert(fake.Writes == 1);
        }
        fake = new Fake();
        fake.Rules[0] = fake.Rules[1] with { Id = "4" };
        await Fails(() => new Rotation(fake, "192.0.2.1").RefreshAsync(true, 49001));
        Assert(fake.Writes == 0);
        Console.WriteLine("OK: rotación, conflictos, puertos ocupados, ambigüedad, fallo de red y cambios externos");
        await Https();
    }
    static X509Certificate2 Cert(string name)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var generated = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1)); return X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }
    static string Hash(X509Certificate2 c) => c.GetCertHashString(HashAlgorithmName.SHA256);
    static async Task Https()
    {
        using var server = Cert("localhost");
        using var admin = Cert("admin");
        using var reader = Cert("reader");
        using var unknown = Cert("unknown");
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        int port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        var origin = "https://127.0.0.1:" + port;
        var path = Path.GetTempFileName();
        var pwd = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        var gateway = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/SafeRD.Host/bin", new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name, "net10.0-windows/SafeRD.Host.dll"));
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(gateway);
        start.ArgumentList.Add("--nat-only");
        var env = start.Environment;
        env["PublicOrigin"] = origin; env["ServerPfx"] = path; env["ServerPassword"] = pwd;
        env["AdminSha256"] = Hash(admin); env["ReaderSha256"] = Hash(reader);
        env["BindAddress"] = "127.0.0.1"; env["Simulation"] = "true"; env["EnableRotation"] = "true";
        env["Logging__LogLevel__Default"] = "Error";
        HttpClient Client(X509Certificate2 cert)
        {
            var h = new HttpClientHandler { UseProxy = false, ServerCertificateCustomValidationCallback = (_, c, _, _) => c != null && Hash(c) == Hash(server) };
            h.ClientCertificates.Add(cert);
            return new HttpClient(h) { BaseAddress = new Uri(origin), Timeout = TimeSpan.FromSeconds(6) };
        }
        using var read = Client(reader);
        using var control = Client(admin);
        using var bad = Client(unknown);
        using var proc = new Process { StartInfo = start };
        File.WriteAllBytes(path, server.Export(X509ContentType.Pfx, pwd));
        bool started = false;
        try
        {
            started = proc.Start();
            for (int i = 0; i < 60; i++)
            {
                try { if (await read.GetStringAsync("/port") == "49001") break; }
                catch (HttpRequestException) { await Task.Delay(150); }
                Assert(!proc.HasExited);
            }
            using var feed = await read.GetAsync("/port");
            Assert(feed.Content.Headers.ContentType?.MediaType == "text/plain");
            Assert(await feed.Content.ReadAsStringAsync() == "49001");
            Assert((await control.GetAsync("/api/bans")).StatusCode == HttpStatusCode.NotFound);
            Assert((await read.GetAsync("/")).StatusCode == HttpStatusCode.Forbidden);
            try { Assert(!(await bad.GetAsync("/port")).IsSuccessStatusCode); } catch (HttpRequestException) { }
            Assert((await control.GetStringAsync("/")).Contains("Puerto WAN"));
            const string rotate = "/rotate?expected=49001";
            Assert((await control.PostAsync(rotate, null)).StatusCode == HttpStatusCode.Forbidden);
            foreach (var client in new[] { read, control })
            {
                client.DefaultRequestHeaders.Add("X-Deco-Action", "rotate");
                client.DefaultRequestHeaders.Add("Origin", origin);
            }
            Assert((await read.PostAsync(rotate, null)).StatusCode == HttpStatusCode.Forbidden);
            var pending = read.GetStringAsync("/port?known=49001");
            await Task.Delay(300); Assert(!pending.IsCompleted);
            (await control.PostAsync(rotate, null)).EnsureSuccessStatusCode();
            var next = await pending;
            Assert(int.Parse(next) >= 49152 && next == await read.GetStringAsync("/port"));
            Assert((await control.PostAsync(rotate, null)).StatusCode == HttpStatusCode.Conflict);
            Console.WriteLine("OK: HTTPS local simulado, mTLS, roles, panel, protección CSRF, notificación y cambio obsoleto");
        }
        finally
        {
            if (started && !proc.HasExited) { proc.Kill(); await proc.WaitForExitAsync(); }
            File.Delete(path);
        }
    }
}
