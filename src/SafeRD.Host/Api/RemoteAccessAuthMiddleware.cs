using System.Net;
using System.Security.Cryptography;
using System.Text;
using DetectorIot.Service.Domain.Abstractions;

namespace DetectorIot.Service.Api;

/// <summary>
/// Protects /api/* when accessed remotely (e.g. via Cloudflare Tunnel or LAN IP) using a constant-time API token check,
/// while allowing direct local loopback requests (127.0.0.1) from the Desktop Dashboard and Windows Tray Icon.
/// </summary>
public sealed class RemoteAccessAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IApiTokenProvider _tokenProvider;

    public RemoteAccessAuthMiddleware(RequestDelegate next, IApiTokenProvider tokenProvider)
    {
        _next = next;
        _tokenProvider = tokenProvider;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (HttpMethods.IsOptions(context.Request.Method))
        {
            await _next(context);
            return;
        }

        if (IsDirectLocalRequest(context))
        {
            await _next(context);
            return;
        }

        var expectedToken = await _tokenProvider.GetOrCreateTokenAsync(context.RequestAborted);
        var providedToken = ExtractToken(context.Request);

        if (!string.IsNullOrWhiteSpace(providedToken) && FixedTimeEquals(expectedToken, providedToken))
        {
            await _next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "Token de acceso remoto inválido o faltante." });
    }

    private static bool IsDirectLocalRequest(HttpContext context)
    {
        if (context.Request.Headers.ContainsKey("Forwarded") ||
            context.Request.Headers.ContainsKey("CF-Connecting-IP") ||
            context.Request.Headers.ContainsKey("X-Forwarded-For"))
        {
            return false;
        }

        var remoteIp = context.Connection.RemoteIpAddress;
        return remoteIp is not null && IPAddress.IsLoopback(remoteIp);
    }

    private static string? ExtractToken(HttpRequest request)
    {
        if (request.Headers.TryGetValue("X-Api-Token", out var headerVal) && !string.IsNullOrWhiteSpace(headerVal))
        {
            return headerVal.ToString().Trim();
        }

        if (request.Headers.TryGetValue("Authorization", out var authVal))
        {
            var raw = authVal.ToString().Trim();
            if (raw.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return raw["Bearer ".Length..].Trim();
            }
        }

        if (request.Query.TryGetValue("token", out var queryVal) && !string.IsNullOrWhiteSpace(queryVal))
        {
            return queryVal.ToString().Trim();
        }

        return null;
    }

    private static bool FixedTimeEquals(string expected, string actual)
    {
        var a = Encoding.UTF8.GetBytes(expected);
        var b = Encoding.UTF8.GetBytes(actual);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
