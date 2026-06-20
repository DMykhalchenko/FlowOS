using System.Security.Claims;
using FlowOS.Web.Components.Pages;
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.Tests.Component;

public sealed class DiscoverPageTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();

    public DiscoverPageTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Fact]
    public void DiscoverPage_RendersCalendarShell_ForAuthenticatedUser()
    {
        var authState = BuildAuthState(ActorGuid);
        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        cut.WaitForAssertion(() => Assert.Contains("cg-shell", cut.Markup));
    }

    [Fact]
    public void DiscoverPage_ShowsNoContextMessage_WhenActorIdMissing()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Alice")], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        cut.WaitForAssertion(() => Assert.Contains("disc-empty", cut.Markup));
    }

    private static Task<AuthenticationState> BuildAuthState(Guid actorId)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "Alice"),
            new Claim("platform_actor_id", actorId.ToString())
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }
}
