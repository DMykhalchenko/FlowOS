using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Xunit;

namespace FlowOS.Tests.Component;

// #1990 — LandingLayout forced data-theme="light" on .lp-root unconditionally, silently overriding
// an authenticated visitor's actual theme (the CSS custom properties re-cascade from the nearest
// [data-theme] ancestor, so the html-level theme.js value was shadowed for anything under .lp-root).
// Anonymous marketing visits (Home, public studio/practitioner pages) must stay always-light by design.
public sealed class LandingLayoutTests : FlowOSTestContext
{
    [Fact]
    public void AnonymousVisitor_ForcesLightTheme()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Equal("light", cut.Find(".lp-root").GetAttribute("data-theme"));
    }

    [Fact]
    public void AuthenticatedVisitor_DoesNotOverrideTheme()
    {
        var cut = RenderLayout(authenticated: true);

        Assert.Null(cut.Find(".lp-root").GetAttribute("data-theme"));
    }

    [Fact]
    public void Exposes_Language_Switcher_On_Every_Public_Page()
    {
        // #3600 — every public page under LandingLayout, not just Home, needs a locale switch.
        // Moved here from Home's own render because it is now the layout's responsibility, not
        // each page's: a page-level render (`Render<Home>()`) no longer includes it.
        var cut = RenderLayout(authenticated: false);

        Assert.Single(cut.FindAll("form.flow-lang-switch"));
        Assert.Single(cut.FindAll("button.flow-lang-cycle"));
    }

    // #3612 — the banner is the layout's, so every public page inherits identity and a way home.
    // Asserted on the LAYOUT with an arbitrary body: a page-level render would prove only that
    // whichever page was picked has a header, which is the state this issue was filed about.
    [Fact]
    public void Renders_The_Public_Banner_With_A_Way_Home()
    {
        var cut = RenderLayout(authenticated: false);

        var brand = cut.Find("header.lp-nav a.lp-brand");
        Assert.Equal("/", brand.GetAttribute("href"));
        Assert.False(string.IsNullOrWhiteSpace(brand.GetAttribute("aria-label")));
        Assert.Single(cut.FindAll("header.lp-nav a[href='/practitioners']"));
    }

    [Fact]
    public void Wraps_The_Body_In_The_Skip_Link_Target()
    {
        var cut = RenderLayout(authenticated: false);

        // The skip link is useless without the landmark it names — assert the pair, not the link.
        Assert.Equal("#lp-main", cut.Find("a.lp-skip").GetAttribute("href"));
        Assert.Contains("Page body", cut.Find("main#lp-main").TextContent);
    }

    [Fact]
    public void AnonymousVisitor_IsOfferedSignInAndRegister()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Single(cut.FindAll("header.lp-nav a[href='/account/sign-in']"));
        Assert.Single(cut.FindAll("header.lp-nav a[href='/account/sign-in?mode=register']"));
    }

    [Fact]
    public void AuthenticatedVisitor_IsOfferedNeitherSignInNorRegister()
    {
        // A signed-in visitor reaches this layout mid-booking (/s/{slug}/book is [Authorize]);
        // «Увійти»/«Почати» are nonsense to them. The rest of the bar must survive the trim —
        // asserting only the absence would pass just as well on a banner that failed to render.
        var cut = RenderLayout(authenticated: true);

        Assert.Empty(cut.FindAll("header.lp-nav a[href^='/account/sign-in']"));
        Assert.Single(cut.FindAll("header.lp-nav a.lp-brand"));
        Assert.Single(cut.FindAll("header.lp-nav a[href='/practitioners']"));
        Assert.Single(cut.FindAll("header.lp-nav button.flow-lang-cycle"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLayout(bool authenticated)
    {
        var identity = authenticated
            ? new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test user")], "test")
            : new ClaimsIdentity();
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<LandingLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }
}
