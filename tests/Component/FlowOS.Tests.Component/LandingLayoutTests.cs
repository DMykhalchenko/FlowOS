using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Xunit;

namespace FlowOS.Tests.Component;

// #1990 — .lp-root forced data-theme="light" unconditionally, overriding an authenticated visitor's
// actual theme (CSS custom properties re-cascade from the nearest [data-theme] ancestor, so the
// html-level theme.js value was shadowed for anything below). #4129 removed the other half too:
// forcing light on ANONYMOUS visitors discarded the OS preference that <html> was still carrying,
// which resurfaced as a flip to dark at login. The layout carries no theme of its own now.
public sealed class LandingLayoutTests : FlowOSTestContext
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NeverCarriesAThemeOfItsOwn(bool authenticated)
    {
        var cut = RenderLayout(authenticated);

        var root = cut.Find(".lp-root");
        Assert.Null(root.GetAttribute("data-theme"));
        Assert.False(root.HasAttribute("data-public-surface"));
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

    // #3825 — the noindex meta USED to be emitted here (#3783), via a LandingLayout-level
    // <HeadContent>. It never actually reached a live page: Blazor's HeadOutlet keeps only the LAST
    // <HeadContent> registered per render, and every page under this layout registers its OWN
    // (og:title etc.), so the layout's was silently dropped on every single public page — a collision
    // this bUnit render never exercised, because it renders LandingLayout alone with no competing
    // page-level HeadContent. `curl`'d staging HTML confirmed zero `meta[name=robots]` on 6/6 checked
    // URLs while robots.txt correctly Disallow'd. Moved to App.razor's own root `<head>` instead — see
    // GtmTagLayerGuardTests-style coverage in tests/Architecture — where no descendant HeadContent can
    // ever compete with it. Left as a marker so a future `<HeadContent>` re-added here fails loudly.
    [Fact]
    public void DoesNotOwnTheNoindexMetaTag_ThatBelongsToAppRazorNow()
    {
        var layoutSource = File.ReadAllText(FindLandingLayoutSourcePath());

        Assert.DoesNotContain("HeadContent", layoutSource);
    }

    private static string FindLandingLayoutSourcePath()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            var candidate = Path.Combine(current, "src/Web/FlowOS.Web/Components/Layout/LandingLayout.razor");
            if (File.Exists(candidate))
                return candidate;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate LandingLayout.razor.");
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
