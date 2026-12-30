using System.Net.Http.Json;
using System.Text.Json;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.PortWatch;

public sealed class PortWatchHttpClient : IPortWatchClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<PortWatchOptions> _options;

    public PortWatchHttpClient(HttpClient httpClient, IOptionsMonitor<PortWatchOptions> options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<PortWatchStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        if (!opts.Enabled)
        {
            return Unavailable("Integración con Port Watch deshabilitada.");
        }

        try
        {
            var url = $"{opts.BaseUrl.TrimEnd('/')}/api/status";
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Unavailable($"Port Watch respondió HTTP {(int)response.StatusCode}.");
            }

            var payload = await response.Content.ReadFromJsonAsync<PortWatchRemoteStatus>(JsonOptions, cancellationToken);
            if (payload is null)
            {
                return Unavailable("Port Watch devolvió un cuerpo vacío.");
            }

            return new PortWatchStatusDto(
                true,
                null,
                payload.LastScanUtc,
                payload.BaselineReady,
                payload.ListenerCount,
                payload.ConnectionCount,
                payload.SensitiveListenerCount,
                payload.Listeners ?? [],
                payload.WatchedConnections ?? [],
                payload.RecentEvents ?? [],
                payload.ActiveBans ?? []);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return Unavailable("Port Watch no está disponible en " + opts.BaseUrl);
        }
    }

    private static PortWatchStatusDto Unavailable(string error) =>
        new(false, error, null, false, 0, 0, 0, [], [], [], []);

    private sealed class PortWatchRemoteStatus
    {
        public DateTimeOffset? LastScanUtc { get; set; }
        public bool BaselineReady { get; set; }
        public int ListenerCount { get; set; }
        public int ConnectionCount { get; set; }
        public int SensitiveListenerCount { get; set; }
        public List<PortWatchListenerDto>? Listeners { get; set; }
        public List<PortWatchConnectionDto>? WatchedConnections { get; set; }
        public List<PortWatchEventDto>? RecentEvents { get; set; }
        public List<PortWatchBanDto>? ActiveBans { get; set; }
    }
}
