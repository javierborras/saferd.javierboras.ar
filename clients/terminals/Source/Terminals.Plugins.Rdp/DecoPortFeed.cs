using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Threading;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Terminals.Connections
{
    // One dedicated reader certificate. No router credentials on the RDP client.
    internal sealed class DecoPortFeed : IDisposable
    {
        private readonly Uri origin;
        private readonly HttpClient client;
        private CancellationTokenSource pending;
        private volatile bool stopped;
        private readonly object sync = new object();

        internal static DecoPortFeed ForFavorite(string name, string host)
        {
            string selected = Environment.GetEnvironmentVariable("DECO_RDP_FAVORITE");
            if (String.IsNullOrWhiteSpace(selected) || !String.Equals(selected, name, StringComparison.OrdinalIgnoreCase))
                return null;

            Uri url = new Uri(Environment.GetEnvironmentVariable("DECO_RDP_ORIGIN"));
            if (url.Scheme != "https" || url.AbsolutePath != "/" || url.UserInfo.Length != 0 ||
                url.Query.Length != 0 || url.Fragment.Length != 0 ||
                !String.Equals(host, url.Host, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("El host RDP debe coincidir con el origen HTTPS de Deco.");

            string fingerprint = Environment.GetEnvironmentVariable("DECO_RDP_READER_SHA256");
            var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            try
            {
                using (var hash = SHA256.Create())
                foreach (var cert in store.Certificates)
                {
                    var actual = BitConverter.ToString(hash.ComputeHash(cert.RawData)).Replace("-", "");
                    if (String.Equals(actual, fingerprint, StringComparison.OrdinalIgnoreCase) && cert.HasPrivateKey)
                        return new DecoPortFeed(url, cert);
                }
            }
            finally { store.Close(); }
            throw new InvalidOperationException("No se encontró el certificado lector de Deco.");
        }

        private DecoPortFeed(Uri url, X509Certificate2 cert)
        {
            origin = url;
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                SslProtocols = SslProtocols.Tls12,
                ClientCertificateOptions = ClientCertificateOption.Manual
            };
            handler.ClientCertificates.Add(cert);
            client = new HttpClient(handler) { MaxResponseContentBufferSize = 16 };
        }

        private int Fetch(int known)
        {
            using (var deadline = new CancellationTokenSource(known == 0 ? 6000 : SafeRD.PortFeed.WaitMilliseconds + 8000))
            {
                lock (sync)
                {
                    if (stopped) throw new ObjectDisposedException("DecoPortFeed");
                    pending = deadline;
                }
                try
                {
                    using (var response = client.GetAsync(new Uri(origin, SafeRD.PortFeed.Query(known)),
                        HttpCompletionOption.ResponseContentRead, deadline.Token).GetAwaiter().GetResult())
                    {
                        response.EnsureSuccessStatusCode();
                        var value = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        int port;
                        if (value.Length > 5 || !Int32.TryParse(value, out port) || port < 1024 || port > 65535)
                            throw new InvalidDataException("Puerto WAN inválido.");
                        return port;
                    }
                }
                finally { lock (sync) { pending = null; } }
            }
        }

        internal void Start(Action<int> onPort, Action onFailure)
        {
            var thread = new Thread(delegate()
            {
                int previous = 0;
                while (!stopped)
                {
                    try
                    {
                        int next = Fetch(previous);
                        if (!stopped && next != previous) onPort(next);
                        previous = next;
                    }
                    catch (Exception)
                    {
                        if (stopped) return;
                        if (previous == 0) { onFailure(); return; }
                        Thread.Sleep(5000);
                    }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        public void Dispose()
        {
            lock (sync)
            {
                stopped = true;
                if (pending != null) pending.Cancel();
                client.Dispose();
            }
        }
    }
}
