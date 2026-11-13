// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #10258 (G4) — the space's Google Business Profile connect. Pins what a code change could silently break: with the release flag
/// off both legs answer 404 (the route does not exist for anyone); with it on the dialog asks for <c>business.manage</c> only,
/// sends the callback of THIS endpoint, and the callback hands the same redirect_uri to the token exchange.
/// </summary>
public sealed class IntegrationsGoogleBusinessConnectEndpointTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("77777777-7777-7777-7777-777777777777"));
    private static readonly Guid HostUserId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    [Theory]
    [InlineData("/connect/integrations/google-business/start")]
    [InlineData("/connect/integrations/google-business/callback?code=c&state=s")]
    public async Task FlagOff_BothLegsAreNotFound(string path)
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Start_FlagOn_AsksForBusinessManageAndSendsItsOwnCallback()
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory(businessProfileFlag: true);
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/integrations/google-business/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var query = HttpUtility.ParseQueryString(response.Headers.Location!.Query);
        Assert.Equal("openid https://www.googleapis.com/auth/business.manage", query["scope"]);
        Assert.Equal("http://localhost/connect/integrations/google-business/callback", query["redirect_uri"]);
        Assert.Equal("offline", query["access_type"]);
        Assert.Equal("consent", query["prompt"]);
    }

    [Fact]
    public async Task Callback_FlagOn_ExchangesWithTheIdenticalRedirectUri_AndReportsTheBusinessCapability()
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory(redirectBaseUrl: "https://staging.mykhalchenko.org", businessProfileFlag: true);
        using var client = HostClient(factory);

        var start = await client.GetAsync("/connect/integrations/google-business/start");
        var startQuery = HttpUtility.ParseQueryString(start.Headers.Location!.Query);

        var callback = await client.GetAsync($"/connect/integrations/google-business/callback?code=auth-code&state={startQuery["state"]}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var location = callback.Headers.Location!;
        var target = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        Assert.Contains("google=connected", target, StringComparison.Ordinal);
        Assert.Contains("cap=business", target, StringComparison.Ordinal);
        Assert.Contains("booking=set", target, StringComparison.Ordinal);
        Assert.Equal(startQuery["redirect_uri"], factory.FakeGoogleOAuthClient.LastRedirectUriReceived);
        Assert.Equal(["http://localhost/"], factory.FakeBusinessImport.BookingLinkBases);
    }

    [Fact]
    public async Task Callback_WhenGoogleDoesNotTakeTheBookingLink_StillConnects_AndSaysTheLinkFailed()
    {
        using var factory = new ConfiguredGoogleOAuthWebFactory(businessProfileFlag: true);
        factory.FakeBusinessImport.BookingLinkSucceeds = false;
        using var client = HostClient(factory);

        var start = await client.GetAsync("/connect/integrations/google-business/start");
        var state = HttpUtility.ParseQueryString(start.Headers.Location!.Query)["state"];
        var callback = await client.GetAsync($"/connect/integrations/google-business/callback?code=auth-code&state={state}");

        var location = callback.Headers.Location!;
        var target = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        Assert.Contains("google=connected", target, StringComparison.Ordinal);
        Assert.Contains("booking=failed", target, StringComparison.Ordinal);
    }

    private static HttpClient HostClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.UserIdHeader, HostUserId.ToString());
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.RoleHeader, FlowOSRoles.Host);
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.TenantHeader, Tenant.Value.ToString());
        return client;
    }
}
