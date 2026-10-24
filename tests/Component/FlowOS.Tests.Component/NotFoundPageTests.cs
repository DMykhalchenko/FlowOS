using System.Security.Claims;
using Bunit;
using FlowOS.Web.Components.Pages.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Component;

// D32-E1 (DEC-292) — the 404 screen: three address hints and two ways out, no dead end.
public sealed class NotFoundPageTests : FlowOSTestContext
{
    [Fact]
    public void Renders_ThreeAddressHints()
    {
        var cut = RenderAs(new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Equal(3, cut.FindAll(".nf-hint").Count);
        Assert.Contains("flowos.in.ua/s/", cut.Markup);
        Assert.Contains("flowos.in.ua/p/", cut.Markup);
    }

    [Fact]
    public void Offers_FindAClass_AndHome()
    {
        var cut = RenderAs(new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Equal("/practitioners", cut.Find("a.nf-primary").GetAttribute("href"));
        Assert.Equal("/", cut.Find("a.nf-secondary").GetAttribute("href"));
    }

    [Fact]
    public void FindAClass_ForASignedInUser_GoesToDiscover()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "u")], "test"));

        var cut = RenderAs(user);

        Assert.Equal("/discover", cut.Find("a.nf-primary").GetAttribute("href"));
    }

    private IRenderedComponent<NotFoundPage> RenderAs(ClaimsPrincipal user)
    {
        // The shared context stubs IAuthorizationService to allow everyone; this page branches on it.
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore();

        return Render<NotFoundPage>(ps => ps.AddCascadingValue(Task.FromResult(new AuthenticationState(user))));
    }
}
