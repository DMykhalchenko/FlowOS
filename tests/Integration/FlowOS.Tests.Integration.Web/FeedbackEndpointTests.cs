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
/// End-to-end coverage for #4153: the public feedback form. An anonymous POST to /public/feedback
/// captures a platform-owned FeedbackSubmission (no tenant, no actor) and PRG-redirects to
/// /feedback?done=1; a validation failure redirects to ?error=... with nothing persisted. Unlike
/// ConversionFormEndpointTests, there is no dedupe key — every valid submission is its own row.
/// PlatformDbContext runs on EF in-memory, so the test needs no Postgres container.
/// </summary>
public sealed class FeedbackEndpointTests(FeedbackWebFactory factory) : IClassFixture<FeedbackWebFactory>
{
    private readonly FeedbackWebFactory _factory = factory.ResetPlatformStore();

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


    [Fact]
    public async Task Post_CapturesSubmission_AndRedirectsToDoneState()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", "Visitor@Example.com"),
            new("Message", "Something looks broken on /pricing"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feedback?done=1", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var submission = Assert.Single(await db.FeedbackSubmissions.ToListAsync());
        Assert.Equal("Margaret", submission.Name);
        Assert.Equal("visitor@example.com", submission.Email!.Value.Value);
        Assert.Equal("Something looks broken on /pricing", submission.Message);
    }

    [Fact]
    public async Task Post_WithNoNameOrEmail_StillCapturesSubmission()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", ""),
            new("Email", ""),
            new("Message", "Just a thought"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feedback?done=1", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var submission = Assert.Single(await db.FeedbackSubmissions.ToListAsync());
        Assert.Null(submission.Name);
        Assert.Null(submission.Email);
    }

    [Fact]
    public async Task Post_WithMissingMessage_RedirectsToError_AndPersistsNothing()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", "you@example.com"),
            new("Message", ""),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/feedback?error=", location);
        Assert.Contains("message", location);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.FeedbackSubmissions.CountAsync());
    }

    [Fact]
    public async Task Post_WithInvalidEmail_RedirectsToError_AndPersistsNothing()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", "not-an-email"),
            new("Message", "A message"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/feedback?error=", location);
        Assert.Contains("email", location);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.FeedbackSubmissions.CountAsync());
    }

    [Fact]
    public async Task Post_WithOverLongMessage_RedirectsToError_AndPersistsNothing()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", "you@example.com"),
            new("Message", new string('a', 5000)),
        ]));

        // Over-length must be a graceful field error, never an uncaught DbUpdateException → 500.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/feedback?error=", location);
        Assert.Contains("message", location);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.FeedbackSubmissions.CountAsync());
    }

    // #4153 — a burst from one source is throttled BEFORE the handler runs, so the over-threshold requests
    // persist nothing. The default "feedback" policy permits 5 per 10-minute window per IP; the 6th
    // submission in the same window is rejected — the limiter's 429 is surfaced through the app's uniform
    // UseStatusCodePagesWithRedirects as a redirect to /error/429 (not the ?done=1 success state), and
    // exactly 5 submissions land. The genuine first submission is never blocked.
    [Fact]
    public async Task Post_BurstFromOneSource_IsThrottled_WithoutPersistingBeyondTheLimit()
    {
        const int permitLimit = 5;   // matches the "feedback" policy default
        using var client = NewClient();

        var locations = new List<string>();
        for (var i = 0; i < permitLimit + 1; i++)
        {
            var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
            [
                new("Name", "Margaret"),
                new("Email", $"bot{i}@example.com"),
                new("Message", $"Message {i}"),
            ]));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            locations.Add(response.Headers.Location?.OriginalString ?? string.Empty);
        }

        Assert.Equal("/feedback?done=1", locations[0]);             // the genuine first submission is never blocked
        Assert.Contains("/error/429", locations[permitLimit]);      // the over-threshold one is rejected, not "done"

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(permitLimit, await db.FeedbackSubmissions.CountAsync());   // the throttled request persisted nothing
    }

    // #5404 — the authenticated /me/feedback page posts through this SAME endpoint and names its own
    // return page via a ReturnTo hidden field, so the PRG redirect comes back to the app shell rather
    // than the public marketing page.
    [Fact]
    public async Task Post_WithReturnToMeFeedback_RedirectsThere_OnSuccess()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", ""),
            new("Message", "Something looks broken in the app"),
            new("ReturnTo", "/me/feedback"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/me/feedback?done=1", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Post_WithReturnToMeFeedback_RedirectsThere_OnValidationError()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", ""),
            new("Message", ""),
            new("ReturnTo", "/me/feedback"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/me/feedback?error=", location);
    }

    // Never an open redirect: this endpoint is AllowAnonymous with no antiforgery token, so an
    // unrecognized ReturnTo must fall back to the public page rather than being trusted as-is.
    [Fact]
    public async Task Post_WithUnrecognizedReturnTo_FallsBackToThePublicPage()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/public/feedback", new FormUrlEncodedContent(
        [
            new("Name", "Margaret"),
            new("Email", ""),
            new("Message", "A message"),
            new("ReturnTo", "https://evil.example.com/"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/feedback?done=1", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Post_Twice_WithSameContent_PersistsTwoRows_NoDedupe()
    {
        // Unlike ConversionForm's (email, city) idempotency, feedback has no natural key — two genuine
        // messages, even identical ones, are two rows.
        using var client = NewClient();

        FormUrlEncodedContent Body() => new(
        [
            new KeyValuePair<string, string>("Name", "Margaret"),
            new KeyValuePair<string, string>("Email", "you@example.com"),
            new KeyValuePair<string, string>("Message", "Same message"),
        ]);

        var first = await client.PostAsync("/public/feedback", Body());
        var second = await client.PostAsync("/public/feedback", Body());

        Assert.Equal("/feedback?done=1", first.Headers.Location?.OriginalString);
        Assert.Equal("/feedback?done=1", second.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(2, await db.FeedbackSubmissions.CountAsync());
    }
}

public sealed class FeedbackWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-feedback-tests", Guid.NewGuid().ToString("N"));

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

            // The feedback endpoint only touches PlatformDbContext — swap it to EF in-memory so the test
            // needs no Postgres container. Dedicated internal provider avoids the "single database
            // provider" clash with the still-registered Npgsql provider. See ConversionFormEndpointTests.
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
