using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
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
        builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(FakeConnectionStrings));
    }
}
