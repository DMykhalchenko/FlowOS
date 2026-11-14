// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// Zoom Z1 (#10373) — the OAuth redirect half of «Підключити Zoom»: start → Zoom's consent page, callback → the connection. Against a FAKE Zoom (the exchange and the account read are swapped for a scripted
// client, never a live Zoom call); IntegrationsDbContext runs on EF in-memory, so no container is needed. The two paths are the ones zoom-integrations-setup.md reserves for the owner's Zoom app.
public sealed class ZoomConnectEndpointTests : IClassFixture<ZoomWebFactory>
{
    private readonly ZoomWebFactory _factory;

    public ZoomConnectEndpointTests(ZoomWebFactory factory) => _factory = factory;

    [Fact]
    public async Task WithTheFlagOff_BothEndpointsAreNotFound()
    {
        using var off = new ZoomWebFactory(flagOn: false);
        using var client = ActorClient(off, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/connect/practitioner-zoom/start")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/connect/practitioner-zoom/callback?code=x&state=y")).StatusCode);
    }

    [Fact]
    public async Task Start_WithNoZoomApp_ReturnsToTeachingSettings_InsteadOfSendingAnEmptyClientIdToZoom()
    {
        using var unconfigured = new ZoomWebFactory(configureZoom: false);
        using var client = ActorClient(unconfigured, Guid.NewGuid());

        var response = await client.GetAsync("/connect/practitioner-zoom/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/settings?place=teach&zoom=unconfigured", Location(response));
    }

    [Fact]
    public async Task Start_WhenConfigured_RedirectsToZooms_ConsentPage_WithTheCallbackTheOwnerRegisters_AndAStateCookie()
    {
        using var client = ActorClient(_factory, Guid.NewGuid());

        var response = await client.GetAsync("/connect/practitioner-zoom/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("zoom.us", location.Host);
        Assert.Equal("/oauth/authorize", location.AbsolutePath);
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal(ZoomWebFactory.ClientId, query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        Assert.EndsWith("/connect/practitioner-zoom/callback", query["redirect_uri"], StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(query["state"]));
        Assert.Null(query["scope"]);
        Assert.Contains(response.Headers, h => h.Key == "Set-Cookie" && h.Value.Any(v => v.StartsWith("fw_zoom_oauth_state=", StringComparison.Ordinal) && v.Contains("httponly", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task Start_WithoutASignIn_IsNotServedToAnAnonymousVisitor()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/connect/practitioner-zoom/start");

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("zoom.us", response.Headers.Location?.OriginalString ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_FullRoundTrip_ConnectsTheCallersOwnZoom_StoresTheTokensEncrypted_AndClearsTheStateCookie()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);
        var state = StateFrom(await client.GetAsync("/connect/practitioner-zoom/start"));

        client.DefaultRequestHeaders.Add("Cookie", $"fw_zoom_oauth_state={state}");
        var callback = await client.GetAsync($"/connect/practitioner-zoom/callback?code=the-code&state={state}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/settings?place=teach&zoom=connected", Location(callback));
        Assert.Contains(callback.Headers.GetValues("Set-Cookie"), v => v.StartsWith("fw_zoom_oauth_state=", StringComparison.Ordinal) && v.Contains("expires=", StringComparison.OrdinalIgnoreCase));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
        var connection = await db.ZoomConnections.SingleAsync(c => c.ActorId == new PlatformActorId(actorId));
        Assert.True(connection.IsConnected);
        Assert.Equal(ZoomPlan.Licensed, connection.Plan);
        Assert.NotNull(connection.AccessTokenRef);
        Assert.DoesNotContain("access-for-the-code", connection.AccessTokenRef, StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-for-the-code", connection.RefreshTokenRef, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_WithAStateThatIsNotOurs_IsRefusedBeforeTheCodeIsUsed()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);
        await client.GetAsync("/connect/practitioner-zoom/start");

        client.DefaultRequestHeaders.Add("Cookie", "fw_zoom_oauth_state=the-real-one");
        var callback = await client.GetAsync("/connect/practitioner-zoom/callback?code=the-code&state=somebody-elses");

        Assert.Equal("/settings?place=teach&zoom=error&reason=session", Location(callback));
        using var scope = _factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>().ZoomConnections.AnyAsync(c => c.ActorId == new PlatformActorId(actorId)));
    }

    [Fact]
    public async Task Callback_WhenThePersonDeclinedInZoom_SaysSo_AndConnectsNothing()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);
        var state = StateFrom(await client.GetAsync("/connect/practitioner-zoom/start"));

        client.DefaultRequestHeaders.Add("Cookie", $"fw_zoom_oauth_state={state}");
        var callback = await client.GetAsync($"/connect/practitioner-zoom/callback?error=access_denied&state={state}");

        Assert.Equal("/settings?place=teach&zoom=error&reason=declined", Location(callback));
        using var scope = _factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>().ZoomConnections.AnyAsync(c => c.ActorId == new PlatformActorId(actorId)));
    }

    [Fact]
    public async Task Callback_WhenZoomRefusesTheCode_IsARefusal_NotAHalfConnection()
    {
        var actorId = Guid.NewGuid();
        using var client = ActorClient(_factory, actorId);
        var state = StateFrom(await client.GetAsync("/connect/practitioner-zoom/start"));

        client.DefaultRequestHeaders.Add("Cookie", $"fw_zoom_oauth_state={state}");
        var callback = await client.GetAsync($"/connect/practitioner-zoom/callback?code={ZoomWebFactory.RefusedCode}&state={state}");

        Assert.Equal("/settings?place=teach&zoom=error&reason=refused", Location(callback));
        using var scope = _factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>().ZoomConnections.AnyAsync(c => c.ActorId == new PlatformActorId(actorId)));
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

    private static string StateFrom(HttpResponseMessage start)
    {
        var setCookie = start.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("fw_zoom_oauth_state=", StringComparison.Ordinal));
        var value = setCookie["fw_zoom_oauth_state=".Length..];
        return value[..value.IndexOf(';')];
    }
}

internal sealed class FakeZoomApiClient : IZoomApiClient
{
    public Task<ZoomTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
        => code == ZoomWebFactory.RefusedCode
            ? Task.FromException<ZoomTokens>(new ZoomApiException(ZoomApiFailure.Unauthorized, "invalid_grant"))
            : Task.FromResult(new ZoomTokens($"access-for-{code}", $"refresh-for-{code}", 3600));

    public Task<ZoomTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<ZoomAccount> GetAccountAsync(string accessToken, CancellationToken cancellationToken) => Task.FromResult(new ZoomAccount("zoom-user", 2));

    public Task<ZoomMeeting> CreateMeetingAsync(string accessToken, ZoomMeetingSpec spec, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task DeleteMeetingAsync(string accessToken, long meetingId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<ZoomListedMeeting>> ListUpcomingMeetingsAsync(string accessToken, CancellationToken cancellationToken) => throw new NotSupportedException();
}

public class ZoomWebFactory : WebApplicationFactory<Program>
{
    public const string ClientId = "test-zoom-client-id";
    public const string RefusedCode = "refused-code";
    public const string WebhookSecret = "test-zoom-webhook-secret-token";

    private readonly bool _flagOn;
    private readonly bool _configureZoom;
    private readonly string _dbName = "zoom-connect-" + Guid.NewGuid().ToString("N");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "flowos-zoom-tests", Guid.NewGuid().ToString("N"));

    // xUnit builds a class fixture through a PARAMETERLESS constructor and refuses a type with more than one public one, so the configured host is the public constructor and the switches are internal (#5256).
    public ZoomWebFactory() : this(flagOn: true, configureZoom: true) { }

    internal ZoomWebFactory(bool flagOn = true, bool configureZoom = true)
    {
        _flagOn = flagOn;
        _configureZoom = configureZoom;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");

        var config = new Dictionary<string, string?>();
        foreach (var name in new[] { "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations", "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram" })
            config[$"ConnectionStrings:{name}"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev";
        config["Release:Integrations:Zoom"] = _flagOn ? "true" : "false";
        if (_configureZoom)
        {
            config["Zoom:ClientId"] = ClientId;
            config["Zoom:ClientSecret"] = "test-zoom-client-secret";
            config["Zoom:WebhookSecretToken"] = WebhookSecret;
        }

        builder.ConfigureAppConfiguration(cfg => cfg.AddInMemoryCollection(config));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_root, "dp-keys")))
                .SetApplicationName("FlowOS");

            var descriptors = services
                .Where(d => d.ServiceType == typeof(IntegrationsDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(IntegrationsDbContext)))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var efProvider = new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();
            services.AddDbContext<IntegrationsDbContext>(options => options
                .UseInMemoryDatabase(_dbName)
                .UseInternalServiceProvider(efProvider));

            services.RemoveAll<IZoomApiClient>();
            services.AddSingleton<IZoomApiClient, FakeZoomApiClient>();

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
