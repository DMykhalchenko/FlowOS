using FlowOS.Web;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3783 — a non-production environment must tell crawlers so itself, by environment, rather than by a
/// file hand-edited on one stand. <c>/robots.txt</c> is the layer a crawler reads FIRST, before it would
/// ever fetch a page to see a noindex meta tag.
/// </summary>
public sealed class RobotsTxtEndpointTests
{
    [Fact]
    public async Task Get_OnStaging_DisallowsEverything_AndAdvertisesNoSitemap()
    {
        await using var factory = new RobotsWebFactory("Staging");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/robots.txt");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Disallow: /", body);
        Assert.DoesNotContain("Sitemap:", body);
        Assert.DoesNotContain("Allow: /", body);
    }

    [Fact]
    public async Task Get_OnProduction_AllowsCrawling_AndAdvertisesSitemap()
    {
        await using var factory = new RobotsWebFactory("Production");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/robots.txt");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Allow: /", body);
        Assert.Contains("Sitemap:", body);
    }
}

public sealed class AiCrawlerPolicyEndpointTests
{
    private static readonly string[] Agents =
    [
        "GPTBot", "OAI-SearchBot", "ChatGPT-User", "ClaudeBot", "Claude-SearchBot",
        "Claude-User", "PerplexityBot", "Perplexity-User", "Google-Extended",
    ];

    // #9978 — the policy (owner ruling 2026-11-09) is stated by the application. A crawler obeys only its
    // most specific group, so every named group must repeat the full Disallow list: a group that said just
    // `Allow: /` would open /account/, /s/*/book/ and /b/ to exactly the agents it names.
    [Fact]
    public async Task Production_NamesEachAiAgent_AndEachGroupRepeatsTheFullDisallowList()
    {
        await using var factory = new RobotsWebFactory("Production");
        using var client = factory.CreateClient();

        var body = await client.GetStringAsync("/robots.txt");
        var groups = body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);

        foreach (var agent in Agents)
        {
            var group = groups.SingleOrDefault(g => g.StartsWith($"User-agent: {agent}\n", StringComparison.Ordinal));
            Assert.True(group is not null, $"{agent} has no group of its own.");
            Assert.Contains("Allow: /\n", group + "\n");
            foreach (var path in new[] { "/admin/", "/api/", "/account/", "/s/*/book/", "/s/*/buy/", "/events/*/book/", "/b/", "/gift/" })
                Assert.Contains($"Disallow: {path}", group);
            Assert.DoesNotContain("Disallow: /\n", group + "\n");
        }

        var wildcard = groups.Single(g => g.StartsWith("User-agent: *\n", StringComparison.Ordinal));
        Assert.Contains("Disallow: /account/", wildcard);
        Assert.Contains("Sitemap: ", body);
    }

    [Fact]
    public async Task Staging_StillDisallowsEveryone_AndNamesNoAgent()
    {
        await using var factory = new RobotsWebFactory("Staging");
        using var client = factory.CreateClient();

        var body = await client.GetStringAsync("/robots.txt");

        Assert.Equal("User-agent: *\nDisallow: /", body.Replace("\r\n", "\n").Trim());
        foreach (var agent in Agents)
            Assert.DoesNotContain(agent, body);
    }

    [Fact]
    public async Task LlmsTxt_OnProduction_IsMarkdownInUkrainian_AndLinksNoPersonOrSpace()
    {
        await using var factory = new RobotsWebFactory("Production");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/llms.txt");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/markdown", response.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("# FlowOS", body);
        Assert.Contains("/practitioners", body);
        Assert.Contains("Довідка", body);
        Assert.DoesNotContain("/p/", body);
        Assert.DoesNotContain("/s/", body);
    }

    [Fact]
    public async Task LlmsTxt_OnStaging_DoesNotExist()
    {
        await using var factory = new RobotsWebFactory("Staging");
        using var client = factory.CreateClient();

        using var noRedirect = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await noRedirect.GetAsync("/llms.txt");

        // Not served: the endpoint answers 404, which the status-code branch may still turn into a redirect
        // (#9973 changes that separately). What must hold on a stand is that the markdown never comes back.
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual("text/markdown", response.Content.Headers.ContentType?.MediaType);
    }
}

public sealed class ClassCatalogueSupplyEndpointTests
{
    // #9976 — the operator's read of the catalogue's supply is for a platform admin only. A caller who is not signed in gets no counts: not a 200, not a body that
    // names a page. (The positive half — what an admin sees — is the builder's unit tests; the policy itself is the platform's, exercised by its own tests.)
    [Fact]
    public async Task AnAnonymousCaller_GetsNoCounts()
    {
        await using var factory = new RobotsWebFactory("Production");
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/api/platform/class-catalogue/supply");
        var body = await response.Content.ReadAsStringAsync();

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("\"pages\"", body);
        Assert.DoesNotContain("thresholds", body);
    }
}

public sealed class SecureCookieEndpointTests
{
    // #9987 (a DAST finding, #9892) — on a deployed environment the cookies carry Secure whatever scheme the app thinks the request had. The test host
    // answers over plain http, which is exactly the state behind the tunnel; if the flag followed the request, the header below would not have it.
    [Fact]
    public async Task OnAStagingHost_TheSessionCookieIsConfiguredSecure()
    {
        await using var factory = new RobotsWebFactory("Staging");

        var session = factory.Services
            .GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>>()
            .Get(Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme);

        Assert.Equal(Microsoft.AspNetCore.Http.CookieSecurePolicy.Always, session.Cookie.SecurePolicy);
    }
}

public sealed class CultureSetCrossSiteEndpointTests
{
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string? secFetchSite)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/culture/set")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["culture"] = "en", ["returnUrl"] = "/pricing" }),
        };
        if (secFetchSite is not null)
            request.Headers.Add("Sec-Fetch-Site", secFetchSite);

        return await client.SendAsync(request);
    }

    private static bool SetsTheCultureCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) && values.Any(c => c.StartsWith(".AspNetCore.Culture=", StringComparison.Ordinal));

    // #9985 (a DAST finding, #9892) — the language switch still works from our own page and from a typed address, and a form on another site is refused with
    // no cookie written. Each refusal has its pass beside it in the same test, on the same running app.
    [Fact]
    public async Task ACrossSiteForm_IsRefused_AndOurOwnPageStillSwitchesTheLanguage()
    {
        await using var factory = new RobotsWebFactory("Production");
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var crossSite = await PostAsync(client, "cross-site");
        var sameSite = await PostAsync(client, "same-site");
        var sameOrigin = await PostAsync(client, "same-origin");
        var typed = await PostAsync(client, "none");
        var noHeader = await PostAsync(client, null);

        Assert.False(SetsTheCultureCookie(crossSite));
        Assert.False(SetsTheCultureCookie(sameSite));
        Assert.NotEqual("/pricing", crossSite.Headers.Location?.OriginalString);
        foreach (var allowed in new[] { sameOrigin, typed, noHeader })
        {
            Assert.True(SetsTheCultureCookie(allowed));
            Assert.Equal("/en/pricing", allowed.Headers.Location?.OriginalString);
        }
    }
}

internal sealed class RobotsWebFactory(string environmentName) : WebApplicationFactory<Program>
{
    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=test;Password=test",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Migrations only auto-run for Development/Container (Program.cs), so "Staging" here exercises
        // the non-production branch without needing a real database — same as "Production" does for the
        // other branch. Neither name maps to actual infra in this test.
        builder.UseEnvironment(environmentName);
        builder.UseSetting("Testing:SeedOnlyExistingTables", "true");
        builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(FakeConnectionStrings));
        builder.ConfigureTestServices(services => services.RemoveBackgroundWork());
    }
}
