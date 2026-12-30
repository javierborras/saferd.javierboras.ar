using System.Net;
using DetectorIot.Service.Api;
using DetectorIot.Service.Domain.Abstractions;
using Microsoft.AspNetCore.Http;

namespace DetectorIot.Tests;

public sealed class RemoteAccessAuthMiddlewareTests
{
    private sealed class FixedTokenProvider(string token) : IApiTokenProvider
    {
        public Task<string> GetOrCreateTokenAsync(CancellationToken ct) => Task.FromResult(token);
    }

    [Fact]
    public async Task DirectLoopbackRequest_IsAllowedWithoutToken()
    {
        var called = false;
        var mw = new RemoteAccessAuthMiddleware(_ => { called = true; return Task.CompletedTask; }, new FixedTokenProvider("secret-123"));
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/api/status";
        ctx.Connection.RemoteIpAddress = IPAddress.Loopback;

        await mw.InvokeAsync(ctx);

        Assert.True(called);
        Assert.Equal(200, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task CloudflareForwardedRequest_WithoutToken_Returns401()
    {
        var called = false;
        var mw = new RemoteAccessAuthMiddleware(_ => { called = true; return Task.CompletedTask; }, new FixedTokenProvider("secret-123"));
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/api/check";
        ctx.Connection.RemoteIpAddress = IPAddress.Loopback;
        ctx.Request.Headers["CF-Connecting-IP"] = "181.45.10.22";

        await mw.InvokeAsync(ctx);

        Assert.False(called);
        Assert.Equal(401, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task CloudflareForwardedRequest_WithValidToken_IsAllowed()
    {
        var called = false;
        var mw = new RemoteAccessAuthMiddleware(_ => { called = true; return Task.CompletedTask; }, new FixedTokenProvider("secret-123"));
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/api/check";
        ctx.Connection.RemoteIpAddress = IPAddress.Loopback;
        ctx.Request.Headers["CF-Connecting-IP"] = "181.45.10.22";
        ctx.Request.Headers["X-Api-Token"] = "secret-123";

        await mw.InvokeAsync(ctx);

        Assert.True(called);
        Assert.Equal(200, ctx.Response.StatusCode);
    }
}
