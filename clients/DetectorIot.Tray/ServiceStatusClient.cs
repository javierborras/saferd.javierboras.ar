using System.Net.Http.Json;
using System.Text.Json;

namespace DetectorIot.Tray;

internal sealed record TrayHealthDto(
    string State,
    string HealthLabel,
    bool IsHealthy,
    bool IsScanning,
    bool IsChecking,
    int ActiveCanaries,
    int EffectiveThresholdK,
    string? LastCheckSummary);

internal sealed class ServiceStatusClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient;

    public string BaseUrl { get; }

    public ServiceStatusClient(string baseUrl)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _httpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(BaseUrl),
            Timeout = TimeSpan.FromSeconds(15)
        };
        var token = Environment.GetEnvironmentVariable("SafeRD_ApiToken");
        if (!string.IsNullOrWhiteSpace(token)) _httpClient.DefaultRequestHeaders.Add("X-Api-Token", token);
    }

    public async Task<TrayHealthDto?> GetStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<TrayHealthDto>("/api/status", JsonOptions, cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> TriggerScanAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var res = await _httpClient.PostAsync("/api/scan", null, cancellationToken);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> TriggerCheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var res = await _httpClient.PostAsync("/api/check", null, cancellationToken);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> TriggerDailyReportAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var res = await _httpClient.PostAsync("/api/notifications/daily", null, cancellationToken);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose() => _httpClient.Dispose();
}
