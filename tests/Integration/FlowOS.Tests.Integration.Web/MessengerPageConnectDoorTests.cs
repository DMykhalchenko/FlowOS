using System.Net;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3970 — what <c>/connect/messenger-page/{surface}/start</c> does on a deployment that has no Meta App.
/// Staging was one: <c>Meta:AppId</c> was unset, so the endpoint built the consent URL with
/// <c>client_id=</c> empty and redirected the studio admin to Facebook, which answered «Недійсний
/// ідентифікатор додатка» — on ITS OWN domain, past every FlowOS surface that could have said what was
/// wrong.
///
/// <para>
/// Withdrawing the settings link (MessengerSettingsBodyTests covers that half) does not close this door:
/// these are plain authorized GETs that a bookmark or a stale tab still reaches. That is #3842's ruling for
/// the social sign-in doors, applied to the door it did not cover.
/// </para>
/// </summary>
public sealed class MessengerPageConnectDoorTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));
    private static readonly Guid HostUserId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Theory]
    [InlineData("facebook")]
    [InlineData("instagram")]
    public async Task Start_WithNoMetaAppId_RedirectsBackToSettings_InsteadOfSendingAnEmptyClientIdToFacebook(
        string surface)
    {
        using var factory = new IntegrationsAdminWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync($"/connect/messenger-page/{surface}/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var target = Location(response);
        Assert.StartsWith("/admin/settings", target, StringComparison.Ordinal);

        var query = HttpUtility.ParseQueryString(target[target.IndexOf('?')..]);
        Assert.Equal("messenger", query["active"]);
        Assert.Equal("unconfigured", query["messenger"]);
    }

    /// <summary>
    /// The control, and the assertion this file would be worthless without: a guard that refuses
    /// UNCONDITIONALLY — an inverted condition, or an options binding that reads a section nobody populates
    /// in any environment — passes both cases above while no studio anywhere can connect a Page. With the
    /// App ID present the same door must still reach Facebook, so the configuration is the only difference
    /// between the two outcomes.
    /// </summary>
    [Fact]
    public async Task Start_WithAMetaAppId_StillReachesFacebook_CarryingIt()
    {
        using var factory = new ConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/messenger-page/facebook/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.Equal("www.facebook.com", location!.Host);

        // Not merely "it left the app": the empty client_id IS the bug, so the value has to be asserted.
        Assert.Equal(
            ConfiguredMetaAppWebFactory.AppId,
            HttpUtility.ParseQueryString(location.Query)["client_id"]);
    }

    /// <summary>
    /// #5664 — Facebook rejects the dialog outright ("The domain of this URL is not included in the app's
    /// domains") when `redirect_uri` is not on the app's "Valid OAuth Redirect URIs" allow-list, and that
    /// allow-list is configured on the LIVE Meta app dashboard, not in this repo — an external system this
    /// test cannot reach. What this test pins instead is the one thing a code change COULD silently break:
    /// the exact `redirect_uri` value FlowOS sends, per surface. Whoever configures the Meta app reads this
    /// value to know what to register (see docs/operations/meta-integrations-setup.md §Step 3); if
    /// `BuildCallbackUri` or the surface routing ever changes shape, this test fails instead of the drift
    /// only surfacing as a live Facebook rejection with no diff to point at.
    /// </summary>
    [Theory]
    [InlineData("facebook")]
    [InlineData("instagram")]
    public async Task Start_WithAMetaAppId_SendsTheExactPerSurfaceCallbackAsRedirectUri(string surface)
    {
        using var factory = new ConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync($"/connect/messenger-page/{surface}/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);

        var redirectUri = HttpUtility.ParseQueryString(location!.Query)["redirect_uri"];
        Assert.Equal(
            $"http://localhost/connect/messenger-page/{surface}/callback",
            redirectUri);
    }

    /// <summary>
    /// An App ID with no App Secret is refused too. The dialog URL would be well-formed — Facebook would
    /// render the consent screen and the admin would grant — and only the code-for-token exchange, which is
    /// signed with the secret, would then fail. That is a worse failure than the reported one: it spends
    /// the admin's consent before reporting a generic error.
    /// </summary>
    [Fact]
    public async Task Start_WithAnAppIdButNoAppSecret_IsAlsoRefused()
    {
        using var factory = new HalfConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/messenger-page/facebook/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("messenger=unconfigured", Location(response), StringComparison.Ordinal);
    }

    /// <summary>
    /// The callback leg refuses on the same condition (it cannot exchange the code without the App ID
    /// either) — and refuses BEFORE reading the code, so an unconfigured deployment never reaches the Graph
    /// API at all.
    /// </summary>
    [Fact]
    public async Task Callback_WithNoMetaAppId_RedirectsBackToSettings()
    {
        using var factory = new IntegrationsAdminWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/messenger-page/facebook/callback?code=irrelevant&state=irrelevant");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("messenger=unconfigured", Location(response), StringComparison.Ordinal);
    }

    /// <summary>
    /// #5626 — every callback failure used to collapse into the same `messenger=error`, indistinguishable
    /// from a misconfigured Meta App that no retry can ever fix. Meta redirecting back with its own
    /// `error` query param (the admin closed the consent dialog, or declined) is the one case that IS
    /// retriable, and now carries `reason=declined` so the settings page can say so.
    /// </summary>
    [Fact]
    public async Task Callback_WithProviderError_RedirectsWithReasonDeclined()
    {
        using var factory = new ConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync(
            "/connect/messenger-page/facebook/callback?error=access_denied&error_description=user+denied");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var target = Location(response);
        Assert.Contains("messenger=error", target, StringComparison.Ordinal);
        Assert.Contains("reason=declined", target, StringComparison.Ordinal);
    }

    /// <summary>
    /// #5626 — no `error` from Meta, but no matching state cookie either (this client never visited
    /// `/start`, so it never received one — the same shape as a stale or reused callback link). Distinct
    /// from `declined`: a plain retry, starting a fresh `/start`, can succeed here.
    /// </summary>
    [Fact]
    public async Task Callback_WithMissingOrMismatchedState_RedirectsWithReasonSession()
    {
        using var factory = new ConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync(
            "/connect/messenger-page/facebook/callback?code=some-code&state=whatever-no-cookie-was-set");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var target = Location(response);
        Assert.Contains("messenger=error", target, StringComparison.Ordinal);
        Assert.Contains("reason=session", target, StringComparison.Ordinal);
    }

    /// <summary>
    /// An unknown surface is still not-found — the unconfigured guard must not swallow the route check, or
    /// a typo'd link would report a credential problem the deployment does not have.
    ///
    /// <para>
    /// The endpoint returns 404, and the assertion is on the LANDING rather than the status because
    /// <c>UseStatusCodePagesWithRedirects("/error/{0}")</c> turns that 404 into a 302 for every path outside
    /// /media, /api and the storefront prefixes (Program.cs). Asserting <c>NotFound</c> here failed against
    /// correct behaviour.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Start_WithAnUnknownSurface_IsStillNotFound()
    {
        using var factory = new IntegrationsAdminWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/messenger-page/tiktok/start");

        var target = Location(response);
        Assert.StartsWith("/error/404", target, StringComparison.Ordinal);
        Assert.DoesNotContain("messenger=unconfigured", target, StringComparison.Ordinal);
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
/// <see cref="IntegrationsAdminWebFactory"/> plus a Meta App ID. Unlike Auth:Social (which Program.cs reads
/// while building the service collection), <c>MetaAppOptions</c> is bound from the "Meta" section on first
/// resolution, so a deferred ConfigureAppConfiguration is enough here.
/// </summary>
internal sealed class ConfiguredMetaAppWebFactory : IntegrationsAdminWebFactory
{
    public const string AppId = "test-meta-app-id";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Meta:AppId"] = AppId,
                // The guard requires both — the code-for-token exchange is signed with the secret.
                ["Meta:AppSecret"] = "test-meta-app-secret",
            }));
    }
}

/// <summary>
/// App ID present, App Secret absent — the state a deployment lands in when only one of the two values was
/// supplied (they come from different places; see docs/operations/meta-integrations-setup.md §Step 4).
/// </summary>
internal sealed class HalfConfiguredMetaAppWebFactory : IntegrationsAdminWebFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?> { ["Meta:AppId"] = "test-meta-app-id" }));
    }
}
