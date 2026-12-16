using System.Net;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Messenger;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Meta v2 L2 (#10243) — the space's «Facebook та Instagram» door, <c>/connect/meta/*</c>. The same guards as
/// <see cref="MessengerPageConnectDoorTests"/> (#3970, #5626), plus the two things this door adds: a configured
/// Facebook Login for Business id travels as <c>config_id</c>, and a refusal says which «Сторінок не знайдено» cause it was.
/// </summary>
public sealed class MetaBusinessConnectDoorTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("55555555-5555-5555-5555-555555555555"));
    private static readonly Guid HostUserId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public async Task Start_WithNoMetaApp_ReturnsToTheIntegrationsSettingsInsteadOfFacebook()
    {
        using var factory = new IntegrationsAdminWebFactory();
        using var client = HostClient(factory);

        var target = Location(await client.GetAsync("/connect/meta/start"));

        Assert.StartsWith("/settings?active=integrations", target, StringComparison.Ordinal);
        Assert.Contains("meta=unconfigured", target, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WithAConfiguration_ReachesFacebookWithConfigIdAndTheExactCallback()
    {
        using var factory = new BusinessLoginMetaAppWebFactory();
        using var client = HostClient(factory);

        var response = await client.GetAsync("/connect/meta/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("www.facebook.com", location.Host);
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal(BusinessLoginMetaAppWebFactory.ConfigId, query["config_id"]);
        Assert.Equal(ConfiguredMetaAppWebFactory.AppId, query["client_id"]);
        // Registered by hand on the Meta app's «Valid OAuth Redirect URIs» (meta-integrations-setup.md) — a change here breaks the live dialog.
        Assert.Equal("http://localhost/connect/meta/callback", query["redirect_uri"]);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("fw_meta_business_oauth_state=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Callback_WhenTheAdminDeclines_ReturnsWithReasonDeclined()
    {
        using var factory = new ConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var target = Location(await client.GetAsync("/connect/meta/callback?error=access_denied"));

        Assert.Contains("meta=error", target, StringComparison.Ordinal);
        Assert.Contains("reason=declined", target, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_WithoutTheStateCookie_ReturnsWithReasonSession()
    {
        using var factory = new ConfiguredMetaAppWebFactory();
        using var client = HostClient(factory);

        var target = Location(await client.GetAsync("/connect/meta/callback?code=c&state=no-cookie-was-set"));

        Assert.Contains("meta=error", target, StringComparison.Ordinal);
        Assert.Contains("reason=session", target, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CompleteMessengerPageConnectHandler.NoPagesPermissionNotGranted, "choice")]
    [InlineData(CompleteMessengerPageConnectHandler.NoPagesNoDirectRole, "role")]
    [InlineData(CompleteMessengerPageConnectHandler.NoPagesAvailable, "unread")]
    [InlineData("messenger.meta_oauth_exchange_rejected", "refused")]
    [InlineData("messenger.meta_pages_rejected", "refused")]
    public void ReasonFor_NamesEachNoPagesCauseAndFoldsTheRestIntoRefused(string refusalKey, string reason)
    {
        Assert.Equal(reason, MetaBusinessConnectEndpoints.ReasonFor(refusalKey));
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
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        return location!.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }
}

/// <summary><see cref="ConfiguredMetaAppWebFactory"/> plus a Facebook Login for Business configuration id.</summary>
internal sealed class BusinessLoginMetaAppWebFactory : IntegrationsAdminWebFactory
{
    public const string ConfigId = "test-business-login-config";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Meta:AppId"] = ConfiguredMetaAppWebFactory.AppId,
                ["Meta:AppSecret"] = "test-meta-app-secret",
                ["Meta:BusinessLoginConfigId"] = ConfigId,
            }));
    }
}
