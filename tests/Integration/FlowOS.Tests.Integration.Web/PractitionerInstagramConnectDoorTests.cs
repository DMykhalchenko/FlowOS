using System.Net;
using System.Web;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Messenger;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Meta v2 L1 (#10243) — a teacher's own Instagram door, <c>/connect/instagram/*</c>: refused in-app with no Instagram app (#3970),
/// otherwise Instagram's own authorize page with <c>instagram_business_basic</c> only, and every refusal returns to «Викладання».
/// </summary>
public sealed class PractitionerInstagramConnectDoorTests
{
    private static readonly Guid UserId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    [Fact]
    public async Task Start_WithNoInstagramApp_ReturnsToTheTeachersSettings()
    {
        using var factory = new IntegrationsAdminWebFactory();
        using var client = TeacherClient(factory);

        var target = Location(await client.GetAsync("/connect/instagram/start"));

        Assert.StartsWith("/settings?place=teach", target, StringComparison.Ordinal);
        Assert.Contains("instagram=unconfigured", target, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WithAnInstagramApp_ReachesInstagramWithTheBasicScopeOnly()
    {
        using var factory = new InstagramLoginWebFactory();
        using var client = TeacherClient(factory);

        var response = await client.GetAsync("/connect/instagram/start");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("www.instagram.com", location.Host);
        Assert.Equal("/oauth/authorize", location.AbsolutePath);
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal(InstagramLoginWebFactory.AppId, query["client_id"]);
        Assert.Equal("instagram_business_basic", query["scope"]);
        Assert.Equal("code", query["response_type"]);
        // Registered by hand on the Instagram product's redirect URLs — a change here breaks the live dialog.
        Assert.Equal("http://localhost/connect/instagram/callback", query["redirect_uri"]);
    }

    [Fact]
    public async Task Callback_WhenThePersonDeclines_ReturnsWithReasonDeclined()
    {
        using var factory = new InstagramLoginWebFactory();
        using var client = TeacherClient(factory);

        var target = Location(await client.GetAsync("/connect/instagram/callback?error=access_denied"));

        Assert.Contains("instagram=error", target, StringComparison.Ordinal);
        Assert.Contains("reason=declined", target, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_WithoutTheStateCookie_ReturnsWithReasonSession()
    {
        using var factory = new InstagramLoginWebFactory();
        using var client = TeacherClient(factory);

        var target = Location(await client.GetAsync("/connect/instagram/callback?code=c&state=no-cookie"));

        Assert.Contains("reason=session", target, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CompletePractitionerInstagramConnectHandler.AccountTaken, "taken")]
    [InlineData("messenger.instagram_exchange_rejected", "refused")]
    [InlineData("messenger.instagram_profile_rejected", "refused")]
    public void ReasonFor_NamesATakenAccount_AndFoldsTheRestIntoRefused(string key, string reason)
    {
        Assert.Equal(reason, PractitionerInstagramConnectEndpoints.ReasonFor(key));
    }

    private static HttpClient TeacherClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.UserIdHeader, UserId.ToString());
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.RoleHeader, FlowOSRoles.Teacher);
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.ActorHeader, UserId.ToString());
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

/// <summary><see cref="IntegrationsAdminWebFactory"/> plus the Instagram Login app of the Meta app.</summary>
internal sealed class InstagramLoginWebFactory : IntegrationsAdminWebFactory
{
    public const string AppId = "test-instagram-app-id";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?> { ["Meta:InstagramAppId"] = AppId, ["Meta:InstagramAppSecret"] = "test-instagram-secret" }));
    }
}
