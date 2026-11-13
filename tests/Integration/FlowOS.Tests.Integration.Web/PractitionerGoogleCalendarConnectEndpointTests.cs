// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416) — the initiate/callback round-trip
// against a FAKE Google OAuth provider (DoD bullet, verbatim): the exchange call is swapped for a
// FakeGoogleOAuthClient, never a live Google request. PractitionerDbContext runs on EF in-memory, so no
// container is needed — reuses ActorTestAuthHandler already defined for PractitionerAvatarEndpointTests
// in this same assembly (internal, same namespace).
public sealed class PractitionerGoogleCalendarConnectEndpointTests(PractitionerOAuthWebFactory factory) : IClassFixture<PractitionerOAuthWebFactory>
{
    private readonly PractitionerOAuthWebFactory _factory = factory;


    [Fact]
    public async Task Start_WithNoGoogleClientId_RedirectsBackToSettings_InsteadOfSendingAnEmptyClientIdToGoogle()
    {
        using var unconfigured = new PractitionerOAuthWebFactory(configureGoogleOAuth: false);
        using var client = ActorClient(unconfigured, Guid.NewGuid());

        var response = await client.GetAsync("/connect/practitioner-google-calendar/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("gcal=unconfigured", Location(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WhenConfigured_RedirectsToGoogle_CarryingTheNonSensitiveScopesAndCookie()
    {
        using var client = ActorClient(_factory, Guid.NewGuid());

        var response = await client.GetAsync("/connect/practitioner-google-calendar/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("accounts.google.com", location.Host);

        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal(PractitionerOAuthWebFactory.ClientId, query["client_id"]);
        Assert.Equal(
            "https://www.googleapis.com/auth/calendar.app.created https://www.googleapis.com/auth/calendar.freebusy", query["scope"]);
        Assert.Equal("offline", query["access_type"]);
        Assert.Equal("consent", query["prompt"]);
        Assert.False(string.IsNullOrEmpty(query["state"]));

        Assert.Contains(response.Headers, h => h.Key == "Set-Cookie" && h.Value.Any(v => v.StartsWith("fw_pract_gcal_oauth_state=")));
    }

    [Fact]
    public async Task Start_CalledTwiceForTheSameActor_LeavesOnlyOnePractitionerIntegrationRow()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);

        // Simulates initiating from two different studio contexts: this endpoint has no studio/tenant
        // parameter at all, so calling it twice for the same actor IS the cross-studio scenario.
        await client.GetAsync("/connect/practitioner-google-calendar/start");
        await client.GetAsync("/connect/practitioner-google-calendar/start");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var rows = db.PractitionerIntegrations
            .Where(i => i.ActorId == new PlatformActorId(actorId) && i.Provider == PractitionerIntegrationProvider.GoogleCalendar)
            .ToList();

        Assert.Single(rows);
    }

    [Fact]
    public async Task Callback_FullRoundTrip_ConnectsAndClearsTheStateCookie()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);

        var start = await client.GetAsync("/connect/practitioner-google-calendar/start");
        var state = ExtractStateCookieValue(start);

        client.DefaultRequestHeaders.Add("Cookie", $"fw_pract_gcal_oauth_state={state}");
        var callback = await client.GetAsync($"/connect/practitioner-google-calendar/callback?code=auth-code&state={state}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Contains("gcal=connected", Location(callback), StringComparison.Ordinal);
        Assert.Contains(callback.Headers, h => h.Key == "Set-Cookie" && h.Value.Any(v => v.StartsWith("fw_pract_gcal_oauth_state=;") || v.Contains("expires=Thu, 01 Jan 1970")));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var integration = db.PractitionerIntegrations.Single(i => i.ActorId == new PlatformActorId(actorId));
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
        Assert.NotNull(integration.Credential);
    }

    [Fact]
    public async Task Callback_WithMismatchedState_RedirectsToError_WithoutCallingTheExchange()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);

        await client.GetAsync("/connect/practitioner-google-calendar/start");

        // A state the endpoint never issued.
        client.DefaultRequestHeaders.Add("Cookie", "fw_pract_gcal_oauth_state=not-the-real-state");
        var callback = await client.GetAsync("/connect/practitioner-google-calendar/callback?code=auth-code&state=not-the-real-state-either");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Contains("gcal=error", Location(callback), StringComparison.Ordinal);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var integration = db.PractitionerIntegrations.SingleOrDefault(i => i.ActorId == new PlatformActorId(actorId));
        // Still Connecting (from Start) — a mismatched state must never even attempt MarkOAuthFailed via
        // the domain, since the request itself isn't trusted as ours.
        Assert.Equal(PractitionerIntegrationStatus.Connecting, integration!.Status);
    }

    [Fact]
    public async Task Callback_WhenProviderDenies_TransitionsToFailed_AndRedirectsToError()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);

        var start = await client.GetAsync("/connect/practitioner-google-calendar/start");
        var state = ExtractStateCookieValue(start);

        client.DefaultRequestHeaders.Add("Cookie", $"fw_pract_gcal_oauth_state={state}");
        var callback = await client.GetAsync($"/connect/practitioner-google-calendar/callback?error=access_denied&state={state}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Contains("gcal=error", Location(callback), StringComparison.Ordinal);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var integration = db.PractitionerIntegrations.Single(i => i.ActorId == new PlatformActorId(actorId));
        Assert.Equal(PractitionerIntegrationStatus.Failed, integration.Status);
        Assert.Null(integration.Credential);
    }

    private static HttpClient ActorClient(WebApplicationFactory<Program> factory, Guid actorId)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(ActorTestAuthHandler.ActorHeader, actorId.ToString());
        return client;
    }

    private static string Location(HttpResponseMessage response)
    {
        var location = response.Headers.Location;
        Assert.NotNull(location);
        return location!.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }

    private static string ExtractStateCookieValue(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("fw_pract_gcal_oauth_state="));
        var value = setCookie["fw_pract_gcal_oauth_state=".Length..];
        return value[..value.IndexOf(';')];
    }
}

// TRC-PRACTITIONER-CALENDAR-001 (#4416) — deterministic fake for the token exchange: any code
// succeeds with fixed tokens, so this test project never depends on network access or real Google
// credentials.
internal sealed class FakeGoogleOAuthClient : IGoogleOAuthClient
{
    public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
        => Task.FromResult(new GoogleOAuthTokenResult("fake-access-token", "fake-refresh-token", 3600));

    public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        => Task.FromResult(new GoogleOAuthTokenResult("fake-refreshed-access-token", null, 3600));

    public Task RevokeAsync(string token, CancellationToken cancellationToken) => Task.CompletedTask;
}

public class PractitionerOAuthWebFactory : WebApplicationFactory<Program>
{
    public const string ClientId = "test-google-client-id";

    private readonly bool _configureGoogleOAuth;
    private readonly string _practitionerDbName = "practitioner-oauth-" + Guid.NewGuid().ToString("N");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "flowos-practitioner-gcal-tests", Guid.NewGuid().ToString("N"));

    // xUnit builds a class fixture through a PARAMETERLESS constructor — an optional parameter does not
    // satisfy that — and refuses a type with more than one public one, so the configured host is the
    // public constructor and the switch is internal (#5256).
    public PractitionerOAuthWebFactory() : this(configureGoogleOAuth: true) { }

    internal PractitionerOAuthWebFactory(bool configureGoogleOAuth) => _configureGoogleOAuth = configureGoogleOAuth;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");

        var config = new Dictionary<string, string?>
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
        if (_configureGoogleOAuth)
        {
            config["GoogleOAuth:ClientId"] = ClientId;
            config["GoogleOAuth:ClientSecret"] = "test-google-client-secret";
        }
        builder.ConfigureAppConfiguration(cfg => cfg.AddInMemoryCollection(config));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_root, "dp-keys")))
                .SetApplicationName("FlowOS");

            var descriptors = services
                .Where(d => d.ServiceType == typeof(PractitionerDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(PractitionerDbContext)))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var practitionerEfProvider = new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();
            services.AddDbContext<PractitionerDbContext>(options => options
                .UseInMemoryDatabase(_practitionerDbName)
                .UseInternalServiceProvider(practitionerEfProvider));

            services.RemoveAll<IGoogleOAuthClient>();
            services.AddSingleton<IGoogleOAuthClient, FakeGoogleOAuthClient>();

            services.AddAuthentication(ActorTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, ActorTestAuthHandler>(ActorTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = ActorTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = ActorTestAuthHandler.SchemeName;
                options.DefaultScheme = ActorTestAuthHandler.SchemeName;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
