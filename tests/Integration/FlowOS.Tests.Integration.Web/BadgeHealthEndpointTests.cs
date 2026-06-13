using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

public sealed class BadgeHealthEndpointTests
{
    [Theory]
    [InlineData(HealthStatus.Healthy, "live", "brightgreen")]
    [InlineData(HealthStatus.Degraded, "degraded", "yellow")]
    [InlineData(HealthStatus.Unhealthy, "unhealthy", "red")]
    public async Task GetBadgesHealth_ReturnsShieldsJson(
        HealthStatus status, string expectedMessage, string expectedColor)
    {
        await using var factory = new BadgeWebFactory(status);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/badges/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("health", root.GetProperty("label").GetString());
        Assert.Equal(expectedMessage, root.GetProperty("message").GetString());
        Assert.Equal(expectedColor, root.GetProperty("color").GetString());
    }
}

internal sealed class BadgeWebFactory(HealthStatus status) : WebApplicationFactory<Program>
{
    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"]      = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Attendance"]    = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Booking"]       = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:CRM"]           = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:ContentHub"]    = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Gamification"]  = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Integrations"]  = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Memberships"]   = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Payments"]      = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Scheduling"]    = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Shop"]          = "Host=localhost;Database=test;Username=test;Password=test",
        ["ConnectionStrings:Telegram"]      = "Host=localhost;Database=test;Username=test;Password=test",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(FakeConnectionStrings));
        builder.ConfigureTestServices(services =>
            services.Configure<HealthCheckServiceOptions>(opts =>
            {
                opts.Registrations.Clear();
                opts.Registrations.Add(new HealthCheckRegistration(
                    "stub",
                    _ => new FixedHealthCheck(status),
                    failureStatus: null,
                    tags: ["ready"]));
            }));
    }
}

internal sealed class FixedHealthCheck(HealthStatus status) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(new HealthCheckResult(status));
}
