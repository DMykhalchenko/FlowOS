// SPDX-License-Identifier: Apache-2.0
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #5375 — the GET handshake Meta performs once, when the webhook subscription is configured. It compares
// hub.verify_token against Meta:WebhookVerifyToken, and the comparison used to treat an UNSET secret as a
// configured empty one: MetaAppOptions defaults the token to string.Empty, ConstantTimeEquals rejects only
// null, so ConstantTimeEquals("", "") was TRUE and an empty hub.verify_token completed the handshake.
//
// Measured on staging before the fix: empty token → 200 with the challenge echoed back, wrong token → refused.
// Both halves are pinned here, because "refuses" alone would pass for a route that refuses everything.
public sealed class MessengerWebhookHandshakeTests
{
    private const string Route = "/messenger/webhook";

    // The defect itself. Without the fix this returns 200 and the body is the caller's own challenge.
    [Fact]
    public async Task WhenTheVerifyTokenIsNotConfigured_AnEmptyTokenIsRefused_NotTreatedAsAMatch()
    {
        await using var factory = new MessengerWebhookFactory(verifyToken: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?hub.mode=subscribe&hub.verify_token=&hub.challenge=PROBE123");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("PROBE123", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // Same unset-secret state, but the caller omits the parameter entirely rather than sending it empty —
    // a null token, which the old code did reject. Kept so the fix cannot regress into only handling one
    // of the two shapes.
    [Fact]
    public async Task WhenTheVerifyTokenIsNotConfigured_AnAbsentTokenIsRefused()
    {
        await using var factory = new MessengerWebhookFactory(verifyToken: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?hub.mode=subscribe&hub.challenge=PROBE123");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // The positive control, and the reason the two refusals above mean anything: with the secret actually
    // configured, the correct token still completes the handshake and gets the challenge back. Without
    // this, every assertion here would pass on a route that had been deleted.
    [Fact]
    public async Task WhenTheVerifyTokenIsConfigured_TheMatchingTokenStillGetsTheChallenge()
    {
        await using var factory = new MessengerWebhookFactory(verifyToken: "the-configured-secret");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?hub.mode=subscribe&hub.verify_token=the-configured-secret&hub.challenge=PROBE123");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("PROBE123", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task WhenTheVerifyTokenIsConfigured_AWrongTokenIsRefused()
    {
        await using var factory = new MessengerWebhookFactory(verifyToken: "the-configured-secret");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?hub.mode=subscribe&hub.verify_token=definitely-wrong&hub.challenge=PROBE123");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // An empty token is not a skeleton key for a stand that IS configured either.
    [Fact]
    public async Task WhenTheVerifyTokenIsConfigured_AnEmptyTokenIsRefused()
    {
        await using var factory = new MessengerWebhookFactory(verifyToken: "the-configured-secret");
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?hub.mode=subscribe&hub.verify_token=&hub.challenge=PROBE123");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}

internal sealed class MessengerWebhookFactory(string? verifyToken) : WebApplicationFactory<Program>
{
    private static readonly string[] Modules =
    [
        "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
        "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram",
    ];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config =>
        {
            var settings = new Dictionary<string, string?>();
            foreach (var module in Modules)
                settings[$"ConnectionStrings:{module}"] = "Host=localhost;Database=test;Username=test;Password=test";


            // null models the UNCONFIGURED stand — the key absent entirely, which is how
            // MetaAppOptions.WebhookVerifyToken ends up as string.Empty. Staging was in exactly this state.
            if (verifyToken is not null)
                settings["Meta:WebhookVerifyToken"] = verifyToken;

            config.AddInMemoryCollection(settings);
        });
    }
}
