// SPDX-License-Identifier: Apache-2.0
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
/// #5139 — /account/login and /account/register carried no rate-limit policy at all; the only brake
/// was Identity lockout, which counts per ACCOUNT and so never sees one source walking many accounts.
/// Feature #5132 makes that walk worth doing, because a phone-number key turns "does this account
/// exist" into a question you ask by posting a number.
///
/// Exercised through TestServer and the real middleware rather than against the partition functions,
/// so the policies are proven to LIMIT, per source, and to be independent of each other.
///
/// What this does NOT prove, said plainly because the gap is the whole point of #5139: these routes
/// are mapped by the test host, not by AccountEndpoints, so deleting `.RequireRateLimiting(...)` from
/// the real registration leaves every test in this file green. That half — the wiring, which is what
/// was actually missing — is guarded by AnonymousAccountDoorsCarryARateLimitTests.
/// </summary>
public sealed class AccountDoorRateLimitTests
{
    [Fact]
    public async Task TheLoginDoor_StopsOneSourceAfterItsBudget_AndLeavesAnotherSourceAlone()
    {
        using var host = BuildHost(loginPermitLimit: 2, registerPermitLimit: 2);
        using var client = host.GetTestClient();

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/login", "192.168.10.1"));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/login", "192.168.10.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostAsync(client, "/account/login", "192.168.10.1"));

        // The control the DoD asks for: legitimate traffic is not cut. A second visitor — the studio
        // next door, or the same person on mobile data — is untouched by the first one's budget.
        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/login", "192.168.10.2"));
    }

    [Fact]
    public async Task TheRegisterDoor_StopsOneSourceAfterItsBudget()
    {
        using var host = BuildHost(loginPermitLimit: 2, registerPermitLimit: 2);
        using var client = host.GetTestClient();

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/register", "192.168.10.3"));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/register", "192.168.10.3"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostAsync(client, "/account/register", "192.168.10.3"));
    }

    /// The #5063 lesson, asserted rather than described: that issue exists because ONE counter ended up
    /// serving two jobs, sized for the first, so tuning it for either silently retuned the other. These
    /// two doors do two jobs, so exhausting one must leave the other with its full budget — and the
    /// same assertion happens to close a second hole, where flooding login would lock out legitimate
    /// registration.
    [Fact]
    public async Task ExhaustingTheLoginBudget_LeavesTheRegisterBudgetIntact()
    {
        using var host = BuildHost(loginPermitLimit: 1, registerPermitLimit: 1);
        using var client = host.GetTestClient();

        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/login", "192.168.10.4"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostAsync(client, "/account/login", "192.168.10.4"));

        // Same source, same window, other door — a separate counter, so a full budget.
        Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/register", "192.168.10.4"));
    }

    /// Control on the toggle itself: with the policy disabled it must become a pass-through rather than
    /// a limiter with a different number. Without this, a test suite that is green because everything
    /// is switched off looks identical to one that is green because the limits work.
    [Fact]
    public async Task WithTheToggleOff_TheDoorIsNotLimited()
    {
        using var host = BuildHost(loginPermitLimit: 1, registerPermitLimit: 1, enabled: false);
        using var client = host.GetTestClient();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, await PostAsync(client, "/account/login", "192.168.10.5"));
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, string path, string sourceIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("CF-Connecting-IP", sourceIp);
        var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static IHost BuildHost(int loginPermitLimit, int registerPermitLimit, bool enabled = true)
    {
        return new HostBuilder()
            .ConfigureWebHost(webHost =>
            {
                webHost.UseTestServer();
                webHost.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AccountLogin:Enabled"] = enabled ? "true" : "false",
                    ["RateLimiting:AccountLogin:PermitLimit"] = loginPermitLimit.ToString(),
                    ["RateLimiting:AccountLogin:WindowMinutes"] = "5",
                    ["RateLimiting:AccountRegister:Enabled"] = enabled ? "true" : "false",
                    ["RateLimiting:AccountRegister:PermitLimit"] = registerPermitLimit.ToString(),
                    ["RateLimiting:AccountRegister:WindowMinutes"] = "60",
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
                    {
                        endpoints.MapPost("/account/login", () => Results.Ok())
                                 .RequireRateLimiting("account-login");
                        endpoints.MapPost("/account/register", () => Results.Ok())
                                 .RequireRateLimiting("account-register");
                    });
                });
            })
            .Start();
    }
}
