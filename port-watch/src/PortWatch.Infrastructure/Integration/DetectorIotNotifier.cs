using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortWatch.Application;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Infrastructure.Integration;

public sealed class DetectorIotNotifier : IDetectorIotNotifier
{
    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<PortWatchOptions> _options;
    private readonly ILogger<DetectorIotNotifier> _logger;

    public DetectorIotNotifier(
        HttpClient httpClient,
        IOptionsMonitor<PortWatchOptions> options,
        ILogger<DetectorIotNotifier> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _logger = logger;
    }

    public async Task<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync(BuildUri("/api/status"), cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    public async Task<bool> PublishAsync(PortWatchEvent watchEvent, CancellationToken cancellationToken)
    {
        if (!_options.CurrentValue.NotifyDetectorIot)
        {
            return false;
        }

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                BuildUri("/api/integrations/portwatch"),
                new
                {
                    watchEvent.TimestampUtc,
                    kind = watchEvent.Kind.ToString(),
                    severity = watchEvent.Severity.ToString(),
                    watchEvent.LocalPort,
                    watchEvent.Message,
                    watchEvent.Details
                },
                cancellationToken);

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo publicar el evento de puerto en Detector IoT.");
            return false;
        }
    }

    private Uri BuildUri(string path)
    {
        var baseUrl = _options.CurrentValue.DetectorIotBaseUrl.TrimEnd('/');
        return new Uri($"{baseUrl}{path}");
    }
}
