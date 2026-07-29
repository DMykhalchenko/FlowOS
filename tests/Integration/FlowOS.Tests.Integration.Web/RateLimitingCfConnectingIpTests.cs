using System.Net;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3347 — staging/prod publish web on 127.0.0.1:8080, reachable only through the cloudflared
/// tunnel container, so context.Connection.RemoteIpAddress is the tunnel's own address for every
/// request and every visitor shared one rate-limit partition. The fix reads the tunnel-supplied
/// CF-Connecting-IP header explicitly (never X-Forwarded-For — see #3345). These tests exercise the
/// real "conversion" policy end-to-end through TestServer + the rate-limiting middleware, not the
/// partition function in isolation, so a regression in wiring (UseRateLimiter, RequireRateLimiting)
/// would fail here too.
/// </summary>
public sealed class RateLimitingCfConnectingIpTests
{
    [Fact]
    public async Task DifferentCfConnectingIp_GetSeparateRateLimitPartitions()
    {
        using var host = BuildHost(permitLimit: 2);
        using var client = host.GetTestClient();

        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, "1.1.1.1"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, "1.1.1.1"));
        // Third request from the same real client exhausts its 2-request budget.
        Assert.Equal(HttpStatusCode.TooManyRequests, await SendAsync(client, "1.1.1.1"));

        // A different real visitor, sharing the same tunnel hop, gets its own budget.
        Assert.Equal(HttpStatusCode.OK, await SendAsync(client, "2.2.2.2"));
    }

    [Fact]
    public async Task MissingCfConnectingIp_FallsBackToRemoteIpAddress()
    {
        // Control: without the header (e.g. local dev, no tunnel in front), the policy must still
        // partition — proving the fallback path itself limits, rather than silently no-limiting.
        using var host = BuildHost(permitLimit: 1);
        using var client = host.GetTestClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/rl-test")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/rl-test")).StatusCode);
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, string cfConnectingIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/rl-test");
        request.Headers.Add("CF-Connecting-IP", cfConnectingIp);
        var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static IHost BuildHost(int permitLimit)
    {
        return new HostBuilder()
            .ConfigureWebHost(webHost =>
            {
                webHost.UseTestServer();
                webHost.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:Conversion:Enabled"] = "true",
                    ["RateLimiting:Conversion:PermitLimit"] = permitLimit.ToString(),
                    ["RateLimiting:Conversion:WindowMinutes"] = "10",
                }));
                webHost.ConfigureServices((context, services) =>
                {
                    services.AddRouting();
                    services.AddFlowOsSecurity(context.Configuration);
                });
                webHost.Configure(app =>
                {
                    app.UseRouting();
                    app.UseRateLimiter();
                    app.UseEndpoints(endpoints =>
                        endpoints.MapGet("/rl-test", () => Results.Ok()).RequireRateLimiting("conversion"));
                });
            })
            .Start();
    }
}
