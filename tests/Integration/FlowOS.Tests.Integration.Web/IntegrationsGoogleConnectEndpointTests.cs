// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5791 — Google answered `redirect_uri_mismatch` for `/connect/integrations/google-calendar/start` on
/// staging. The actual cause was external to this repo (the URI was never added to the OAuth client's
/// "Authorized redirect URIs" — google-integrations-setup.md § <c>Calendar Connect callback URIs</c>), so
/// no test here can reach that half. What this file pins is the one thing a code change COULD silently
/// break on top of a correct console registration: the exact <c>redirect_uri</c> FlowOS sends, and — the
/// invariant Google's own OAuth spec enforces independently of the console allow-list — that
/// <c>StartAsync</c> and <c>CallbackAsync</c> build the BYTE-IDENTICAL value. A regression that derived
/// the two from different sources (say, one honouring <c>GoogleOAuth:RedirectBaseUrl</c> and the other
/// still falling back to the live request) would produce a well-formed, individually registerable URI on
/// each leg and still fail with this exact bug's error message, for a reason no console change could fix.
/// </summary>
public sealed class IntegrationsGoogleConnectEndpointTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("77777777-7777-7777-7777-777777777777"));
    private static readonly Guid HostUserId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    [Fact]
    public async Task Start_WithNoGoogleOAuthClient_RedirectsBackToSettings_InsteadOfSendingAnEmptyClientIdToGoogle()
    {
        using var factory = new IntegrationsAdminWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/integrations/google-calendar/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("google=unconfigured", Location(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WithGoogleOAuthConfigured_SendsTheExactCallbackAsRedirectUri()
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/integrations/google-calendar/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.Equal("accounts.google.com", location!.Host);

        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal(ConfiguredGoogleOAuthWebFactory.ClientId, query["client_id"]);
        Assert.Equal(
            "http://localhost/connect/integrations/google-calendar/callback",
            query["redirect_uri"]);
    }

    [Fact]
    public async Task Start_WithARedirectBaseUrlConfigured_OverridesTheRequestDerivedHost()
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory(redirectBaseUrl: "https://staging.mykhalchenko.org");
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/integrations/google-calendar/start");

        var location = response.Headers.Location;
        Assert.NotNull(location);
        var query = HttpUtility.ParseQueryString(location!.Query);
        Assert.Equal(
            "https://staging.mykhalchenko.org/connect/integrations/google-calendar/callback",
            query["redirect_uri"]);
    }

    /// <summary>
    /// The invariant #5791's own reproduction cannot distinguish from a console-registration gap: the
    /// code-for-token exchange must send the SAME redirect_uri the authorize dialog carried. See the class
    /// doc comment for why this is a distinct failure mode from the one the bug actually reported.
    /// </summary>
    [Fact]
    public async Task Callback_ExchangesTheCode_UsingTheIdenticalRedirectUriStartSentToGoogle()
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory(redirectBaseUrl: "https://staging.mykhalchenko.org");
        using var client = HostClient(factory);

        var start = await client.GetAsync("/connect/integrations/google-calendar/start");
        var startQuery = HttpUtility.ParseQueryString(start.Headers.Location!.Query);
        var startedRedirectUri = startQuery["redirect_uri"];
        var state = startQuery["state"];

        var callback = await client.GetAsync($"/connect/integrations/google-calendar/callback?code=auth-code&state={state}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Contains("google=connected", Location(callback), StringComparison.Ordinal);
        Assert.Equal(startedRedirectUri, factory.FakeGoogleOAuthClient.LastRedirectUriReceived);
    }

    private static HttpClient HostClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.UserIdHeader, HostUserId.ToString());
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.RoleHeader, FlowOSRoles.Host);
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.TenantHeader, Tenant.Value.ToString());
        return client;
    }

    private static string Location(HttpResponseMessage response)
    {
        var location = response.Headers.Location;
        Assert.NotNull(location);
        return location!.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }
}

/// <summary>
/// <see cref="IntegrationsAdminWebFactory"/> plus a Google OAuth client, following
/// <c>ConfiguredMetaAppWebFactory</c>'s convention (MessengerPageConnectDoorTests) closely — and swapping
/// in a fake <see cref="IGoogleOAuthClient"/> that records the <c>redirectUri</c> it receives, so the
/// callback leg's value can be compared against the start leg's without a live Google token endpoint.
/// </summary>
internal sealed class ConfiguredGoogleOAuthWebFactory : IntegrationsAdminWebFactory
{
    public const string ClientId = "test-google-client-id";

    private readonly string? _redirectBaseUrl;
    private readonly bool _businessProfileFlag;

    public FakeIntegrationsGoogleOAuthClient FakeGoogleOAuthClient { get; } = new();

    public FakeGoogleBusinessImportClient FakeBusinessImport { get; } = new();

    public ConfiguredGoogleOAuthWebFactory(string? redirectBaseUrl = null, bool businessProfileFlag = false)
    {
        _redirectBaseUrl = redirectBaseUrl;
        _businessProfileFlag = businessProfileFlag;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        var config = new Dictionary<string, string?>
        {
            ["GoogleOAuth:ClientId"] = ClientId,
            ["GoogleOAuth:ClientSecret"] = "test-google-client-secret",
        };
        if (_redirectBaseUrl is not null)
            config["GoogleOAuth:RedirectBaseUrl"] = _redirectBaseUrl;
        if (_businessProfileFlag)
            config["Release:Integrations:GoogleBusinessProfile"] = "true";

        builder.ConfigureAppConfiguration(cfg => cfg.AddInMemoryCollection(config));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IGoogleOAuthClient>();
            services.AddSingleton<IGoogleOAuthClient>(FakeGoogleOAuthClient);
            services.RemoveAll<FlowOS.Web.Admin.IGoogleBusinessImportClient>();
            services.AddSingleton<FlowOS.Web.Admin.IGoogleBusinessImportClient>(FakeBusinessImport);
        });
    }
}

/// <summary>
/// Deterministic fake for the token exchange: any code succeeds with fixed tokens, so this test project
/// never depends on network access or real Google credentials. Records the <c>redirectUri</c> argument it
/// was called with — the assertion <see cref="IntegrationsGoogleConnectEndpointTests.Callback_ExchangesTheCode_UsingTheIdenticalRedirectUriStartSentToGoogle"/>
/// exists to make.
/// </summary>
internal sealed class FakeIntegrationsGoogleOAuthClient : IGoogleOAuthClient
{
    public string? LastRedirectUriReceived { get; private set; }

    public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        LastRedirectUriReceived = redirectUri;
        return Task.FromResult(new GoogleOAuthTokenResult("fake-access-token", "fake-refresh-token", 3600, "fake-google-sub"));
    }

    public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        => Task.FromResult(new GoogleOAuthTokenResult("fake-refreshed-access-token", null, 3600, null));
}

/// <summary>The Business Profile import client without Google: records the booking-link calls and answers as configured.</summary>
internal sealed class FakeGoogleBusinessImportClient : FlowOS.Web.Admin.IGoogleBusinessImportClient
{
    public bool BookingLinkSucceeds { get; set; } = true;

    public List<string> BookingLinkBases { get; } = [];

    public Task<bool> IsConnectedAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<FlowOS.Web.Admin.GoogleBusinessImportPreview?> GetPreviewAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Web.Admin.GoogleBusinessImportPreview?>(null);

    public Task ApplyAsync(TenantId tenantId, string actor, FlowOS.Web.Admin.GoogleBusinessImportSelection selection, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task<bool> SetBookingLinkAsync(TenantId tenantId, string requestBaseUri, CancellationToken cancellationToken)
    {
        BookingLinkBases.Add(requestBaseUri);
        return Task.FromResult(BookingLinkSucceeds);
    }
}
