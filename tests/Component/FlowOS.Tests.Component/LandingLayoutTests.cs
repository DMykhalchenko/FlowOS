using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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

    // #3783 — a non-production environment (Staging, Demo, …) must tell search engines not to index it,
    // by environment, not by a file hand-edited on one stand. Asserted on the LAYOUT, same reasoning as
    // the banner test above: every public page shares LandingLayout, so this is the one place that
    // covers all of them.
    [Fact]
    public void NonProductionEnvironment_EmitsNoindexMetaTag()
    {
        var cut = RenderLayoutWithHead(authenticated: false, environmentName: "Staging");

        cut.WaitForAssertion(() =>
        {
            var meta = cut.Find("meta[name='robots']");
            Assert.Equal("noindex, nofollow", meta.GetAttribute("content"));
        });
    }

    [Fact]
    public void ProductionEnvironment_DoesNotEmitNoindexMetaTag()
    {
        var cut = RenderLayoutWithHead(authenticated: false, environmentName: "Production");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("meta[name='robots']")));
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

    // <HeadContent> output only shows up in rendered markup alongside a <HeadOutlet> (same technique as
    // PublicContentPageTests' SEO meta assertions) — RenderLayout above has none, so the noindex tag
    // needs this second helper rather than a flag on the first.
    private IRenderedComponent<IComponent> RenderLayoutWithHead(bool authenticated, string environmentName)
    {
        Services.AddSingleton<IHostEnvironment>(new FakeHostEnvironment(environmentName));
        JSInterop.Mode = JSRuntimeMode.Loose;

        var identity = authenticated
            ? new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test user")], "test")
            : new ClaimsIdentity();
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));

        return Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<CascadingValue<Task<AuthenticationState>>>(1);
            builder.AddAttribute(2, nameof(CascadingValue<Task<AuthenticationState>>.Value), authState);
            builder.AddAttribute(3, "ChildContent", (RenderFragment)(childBuilder =>
            {
                childBuilder.OpenComponent<LandingLayout>(0);
                childBuilder.AddAttribute(1, nameof(LandingLayout.Body),
                    (RenderFragment)(bodyBuilder => bodyBuilder.AddContent(0, "Page body")));
                childBuilder.CloseComponent();
            }));
            builder.CloseComponent();
        });
    }
}
