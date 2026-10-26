using System.Net;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// End-to-end coverage for #2635: the public locale-density conversion form. An anonymous POST to
/// /public/conversion captures a platform-owned ConversionLead (no tenant, no actor) and PRG-redirects
/// to /bring-flowos?done=1; a validation failure redirects to ?error=... with no lead persisted; a
/// double-submit for the same (email, city) is idempotent. PlatformDbContext runs on EF in-memory, so
/// the test needs no Postgres container. (The DB-level unique index backstop is only exercisable against
/// real Postgres — the in-memory idempotency here is the handler's own dedupe check.)
/// </summary>
public sealed class ConversionFormEndpointTests(ConversionWebFactory factory) : IClassFixture<ConversionWebFactory>
{
    private readonly ConversionWebFactory _factory = factory.ResetPlatformStore();

    // The rate-limit policies here partition per CLIENT IP (CF-Connecting-IP, see SecurityExtensions),
    // and the limiter lives in the host — which is now shared by the whole class (#5256). Giving each
    // test its own source address is what keeps "a burst from ONE source is throttled" a statement about
    // one source rather than about whatever the previous [Fact] already spent.
    private readonly string _sourceIp = $"198.51.100.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);
        return client;
    }


    // #7575 — the board's form posts a Role, a space name and ONE contact; the legacy form keeps working beside it.
    [Fact]
    public async Task Post_FromTheBoardForm_CapturesTheApplication_AndNeverEchoesTheContact()
    {
        using var client = NewClient();

        var ok = await client.PostAsync("/public/conversion", new FormUrlEncodedContent(
        [
            new("Role", "Owner"),
            new("SpaceName", "Простір дихання"),
            new("Contact", "+380 67 123 45 67"),
            new("City", "Lviv"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal("/bring-flowos?done=1", ok.Headers.Location?.OriginalString);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var lead = Assert.Single(await db.ConversionLeads.ToListAsync());
            Assert.Equal("Простір дихання", lead.SpaceName);
            Assert.Equal(Modules.Platform.Domain.Conversion.ConversionLeadRole.Owner, lead.Role);
            Assert.Null(lead.Email);
            Assert.Equal(Modules.Platform.Domain.Conversion.LeadContactKind.Phone, lead.Contact!.Value.Kind);
        }

        var bad = await client.PostAsync("/public/conversion", new FormUrlEncodedContent(
        [
            new("Role", "Owner"),
            new("SpaceName", "Простір"),
            new("Contact", "+380 99 000 11 22 not-a-number"),
            new("City", "Lviv"),
        ]));

        var location = bad.Headers.Location?.OriginalString ?? string.Empty;
        Assert.Equal(HttpStatusCode.Redirect, bad.StatusCode);
        Assert.StartsWith("/bring-flowos?error=contact", location);
        Assert.DoesNotContain("380", location);
        using var again = _factory.Services.CreateScope();
        Assert.Single(await again.ServiceProvider.GetRequiredService<PlatformDbContext>().ConversionLeads.ToListAsync());
    }

    [Fact]
    public async Task Post_CapturesLead_AndRedirectsToDoneState()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/conversion", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", "Practitioner@Example.com"),
            new("City", "Lviv"),
            new("Discipline", "Yoga"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/bring-flowos?done=1", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var lead = Assert.Single(await db.ConversionLeads.ToListAsync());
        Assert.Equal("Margaret", lead.SpaceName);
        Assert.Equal("practitioner@example.com", lead.Email!.Value.Value);
        Assert.Equal("Lviv", lead.City);
        Assert.Equal("Yoga", lead.Discipline);
    }

    [Fact]
    public async Task Post_WithMissingCity_RedirectsToError_AndPersistsNothing()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/conversion", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", "you@example.com"),
            new("City", ""),
            new("Discipline", ""),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/bring-flowos?error=", location);
        Assert.Contains("city", location);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.ConversionLeads.CountAsync());
    }

    [Fact]
    public async Task Post_WithOverLongName_RedirectsToError_AndPersistsNothing()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/conversion", new FormUrlEncodedContent(
        [
            new("Name", new string('a', 5000)),
            new("Email", "you@example.com"),
            new("City", "Lviv"),
            new("Discipline", ""),
        ]));

        // Over-length must be a graceful field error, never an uncaught DbUpdateException → 500.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/bring-flowos?error=", location);
        Assert.Contains("name", location);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.ConversionLeads.CountAsync());
    }

    // #2886 — a burst from one source is throttled BEFORE the handler runs, so the over-threshold requests
    // persist no leads. The default "conversion" policy permits 5 per 10-minute window per IP; the 6th distinct
    // submission in the same window is rejected — the limiter's 429 is surfaced through the app's uniform
    // UseStatusCodePagesWithRedirects as a redirect to /error/429 (not the ?done=1 success state), and exactly
    // 5 leads land. The genuine first submission is never blocked. All requests share one rate-limit partition
    // here (TestServer's single RemoteIpAddress).
    [Fact]
    public async Task Post_BurstFromOneSource_IsThrottled_WithoutPersistingBeyondTheLimit()
    {
        const int permitLimit = 5;   // matches the "conversion" policy default
        using var client = NewClient();

        var locations = new List<string>();
        for (var i = 0; i < permitLimit + 1; i++)
        {
            var response = await client.PostAsync("/public/conversion", new FormUrlEncodedContent(
            [
                new("Name", "Margaret"),
                new("Email", $"bot{i}@example.com"),   // distinct (email, city) so the dedupe index never hides one
                new("City", "Lviv"),
                new("Discipline", ""),
            ]));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            locations.Add(response.Headers.Location?.OriginalString ?? string.Empty);
        }

        Assert.Equal("/bring-flowos?done=1", locations[0]);          // the genuine first submission is never blocked
        Assert.Contains("/error/429", locations[permitLimit]);      // the over-threshold one is rejected, not "done"

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(permitLimit, await db.ConversionLeads.CountAsync());   // the throttled request persisted nothing
    }

    [Fact]
    public async Task Post_TwiceForSameEmailAndCity_IsIdempotent()
    {
        using var client = NewClient();

        FormUrlEncodedContent Body() => new(
        [
            new KeyValuePair<string, string>("Name", "Margaret"),
            new KeyValuePair<string, string>("Email", "you@example.com"),
            new KeyValuePair<string, string>("City", "Lviv"),
            new KeyValuePair<string, string>("Discipline", ""),
        ]);

        var first = await client.PostAsync("/public/conversion", Body());
        var second = await client.PostAsync("/public/conversion", Body());

        Assert.Equal("/bring-flowos?done=1", first.Headers.Location?.OriginalString);
        Assert.Equal("/bring-flowos?done=1", second.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(1, await db.ConversionLeads.CountAsync());
    }
}

public sealed class ConversionWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-conversion-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");

    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // The conversion endpoint only touches PlatformDbContext — swap it to EF in-memory so the test
            // needs no Postgres container. Dedicated internal provider avoids the "single database provider"
            // clash with the still-registered Npgsql provider. See RegisterDefaultFacetEndpointTests.
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            SwapToInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);
        });
    }

    private static void SwapToInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();
        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(dbName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
