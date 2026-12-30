using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class BanService : IBanService
{
    private readonly IFailedLogonReader _logonReader;
    private readonly IBanRepository _bans;
    private readonly IFirewallBanEnforcer _firewall;
    private readonly BanDecisionPolicy _policy;
    private readonly ISystemClock _clock;
    private readonly IOptionsMonitor<PortWatchOptions> _options;
    private readonly ILogger<BanService> _logger;

    public BanService(
        IFailedLogonReader logonReader,
        IBanRepository bans,
        IFirewallBanEnforcer firewall,
        BanDecisionPolicy policy,
        ISystemClock clock,
        IOptionsMonitor<PortWatchOptions> options,
        ILogger<BanService> logger)
    {
        _logonReader = logonReader;
        _bans = bans;
        _firewall = firewall;
        _policy = policy;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public Task<IReadOnlyList<FirewallBan>> GetActiveBansAsync(CancellationToken cancellationToken) =>
        _bans.GetActiveBansAsync(_clock.UtcNow, cancellationToken);

    public async Task ProcessFailedLogonsAsync(CancellationToken cancellationToken)
    {
        var cursor = await _bans.GetLogCursorAsync(cancellationToken);
        var attempts = _logonReader.ReadAfter(cursor, 200);
        if (attempts.Count == 0)
        {
            return;
        }

        if (cursor == 0)
        {
            var latest = attempts.Max(a => a.RecordId);
            await _bans.SaveLogCursorAsync(latest, cancellationToken);
            _logger.LogInformation("Cursor de 4625 inicializado en {RecordId}. No se banean fallos históricos.", latest);
            return;
        }

        foreach (var attempt in attempts.OrderBy(a => a.RecordId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await HandleAttemptAsync(attempt, cancellationToken);
            await _bans.SaveLogCursorAsync(attempt.RecordId, cancellationToken);
        }
    }

    public async Task ExpireBansAsync(CancellationToken cancellationToken)
    {
        var expired = await _bans.GetExpiredBansAsync(_clock.UtcNow, cancellationToken);
        foreach (var ban in expired)
        {
            await UnbanCoreAsync(ban.IpAddress, "vencido", cancellationToken);
        }
    }

    public async Task<bool> UnbanAsync(string ipAddress, CancellationToken cancellationToken)
    {
        if (!IpAddressClassifier.TryNormalize(ipAddress, out var ip))
        {
            return false;
        }

        var existing = await _bans.GetBanAsync(ip, cancellationToken);
        if (existing is null)
        {
            _firewall.Unban(ip);
            return false;
        }

        await UnbanCoreAsync(ip, "manual", cancellationToken);
        return true;
    }

    public async Task ReapplyActiveBansAsync(CancellationToken cancellationToken)
    {
        var active = await _bans.GetActiveBansAsync(_clock.UtcNow, cancellationToken);
        foreach (var ban in active)
        {
            _firewall.Ban(ban.IpAddress);
        }
    }

    public async Task ApplyRescueFileAsync(CancellationToken cancellationToken)
    {
        var path = _options.CurrentValue.RescueUnbanFile;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        string[] lines;
        try
        {
            lines = await File.ReadAllLinesAsync(path, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo leer el archivo de rescate {Path}", path);
            return;
        }

        foreach (var line in lines)
        {
            if (IpAddressClassifier.TryNormalize(line, out var ip))
            {
                await UnbanAsync(ip, cancellationToken);
            }
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo borrar el archivo de rescate {Path}", path);
        }
    }

    private async Task HandleAttemptAsync(FailedLogonAttempt attempt, CancellationToken cancellationToken)
    {
        if (!_policy.ShouldConsider(attempt) ||
            !IpAddressClassifier.TryNormalize(attempt.IpAddress, out var ip))
        {
            return;
        }

        var normalized = attempt with { IpAddress = ip };
        await _bans.AddFailureAsync(normalized, cancellationToken);

        var failures = await _bans.CountRecentFailuresAsync(ip, _policy.WindowStart(_clock.UtcNow), cancellationToken);
        if (!_policy.ShouldBan(failures))
        {
            return;
        }

        var existing = await _bans.GetBanAsync(ip, cancellationToken);
        if (existing is not null && existing.ExpiresAtUtc > _clock.UtcNow)
        {
            return;
        }

        var ban = new FirewallBan(
            ip,
            $"RDP: {failures} fallos de login en {_options.CurrentValue.FailedLogonWindowMinutes} min",
            _clock.UtcNow,
            _policy.ComputeExpiry(_clock.UtcNow),
            failures);

        _firewall.Ban(ip);
        await _bans.UpsertBanAsync(ban, cancellationToken);
        _logger.LogWarning("IP {Ip} baneada en Windows Firewall hasta {Expires}", ip, ban.ExpiresAtUtc);
    }

    private async Task UnbanCoreAsync(string ip, string reason, CancellationToken cancellationToken)
    {
        _firewall.Unban(ip);
        await _bans.RemoveBanAsync(ip, cancellationToken);
        _logger.LogInformation("IP {Ip} desbaneada ({Reason})", ip, reason);
    }
}
