using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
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

        // #6693 — both languages are visible (EN | UA), not one cycle badge that reads as a label,
        // and the theme toggle sits beside it in the same bar.
        Assert.Single(cut.FindAll("header.lp-nav form.flow-lang-switch"));
        Assert.Equal(2, cut.FindAll("header.lp-nav button.flow-lang-opt").Count);
        Assert.Single(cut.FindAll("header.lp-nav button[data-theme-toggle]"));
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
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/p/mira");

        var cut = RenderLayout(authenticated: false);

        // The skip link is useless without the landmark it names — assert the pair, not the link.
        Assert.Equal("/p/mira#lp-main", cut.Find("a.lp-skip").GetAttribute("href"));
        Assert.Contains("Page body", cut.Find("main#lp-main").TextContent);
    }

    // #5468 — a bare "#lp-main" is resolved against App.razor's <base href="/">, not against the
    // current path, so on every non-root public page the skip link navigated to the marketing
    // homepage instead of jumping to the landmark below it. The href has to name the page it is on.
    [Theory]
    [InlineData("http://localhost/p/mira", "/p/mira#lp-main")]
    [InlineData("http://localhost/s/aikido-kyiv?lang=uk", "/s/aikido-kyiv?lang=uk#lp-main")]
    [InlineData("http://localhost/practitioners#lp-main", "/practitioners#lp-main")]
    [InlineData("http://localhost/", "/#lp-main")]
    public void SkipLink_StaysOnTheCurrentPage(string url, string expected)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        var cut = RenderLayout(authenticated: false);

        Assert.Equal(expected, cut.Find("a.lp-skip").GetAttribute("href"));
    }

    [Fact]
    public void SkipLink_FollowsClientSideNavigation()
    {
        // The layout instance is reused across routes under the same layout, so a href computed once
        // at first render would keep pointing at whichever public page the visitor happened to enter
        // on — the same broken destination this bug is about, one navigation later. The router
        // re-renders the layout with the new @Body on such a navigation; this reproduces that pair
        // (navigate, then re-render) rather than a mechanism of its own.
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("http://localhost/practitioners");

        var cut = RenderLayout(authenticated: false);
        Assert.Equal("/practitioners#lp-main", cut.Find("a.lp-skip").GetAttribute("href"));

        navigation.NavigateTo("http://localhost/p/mira");
        cut.FindComponent<LandingLayout>().Render(parameters => parameters
            .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Another page body"))));

        Assert.Equal("/p/mira#lp-main", cut.Find("a.lp-skip").GetAttribute("href"));
        Assert.Contains("Another page body", cut.Find("main#lp-main").TextContent);
    }

    // #5468, the other half. Landing on the right URL is not the same as skipping: Blazor intercepts
    // a same-page hash click, calls preventDefault() and only scrollIntoView()s, so the browser's own
    // fragment behaviour — which moves the sequential-focus starting point — never runs. Measured
    // live before the fix: after Enter on the link, focus was still ON the link and the next Tab
    // landed back on the nav's wordmark. skip-link.js moves focus; tabindex="-1" is what lets it,
    // without putting <main> into the tab order.
    [Fact]
    public void SkipLink_Target_IsProgrammaticallyFocusable()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Equal("-1", cut.Find("main#lp-main").GetAttribute("tabindex"));
    }

    [Fact]
    public void App_LoadsTheScriptThatMovesFocusIntoTheLandmark()
    {
        // The JS half is load-bearing and invisible from this render: without it the link scrolls and
        // skips nothing, which no assertion on the layout's own markup can see.
        var app = File.ReadAllText(RepoFile("src/Web/FlowOS.Web/Components/App.razor"));
        var script = File.ReadAllText(RepoFile("src/Web/FlowOS.Web/wwwroot/js/skip-link.js"));

        Assert.Contains("js/skip-link.js", app);
        Assert.Contains("a.lp-skip", script);
        Assert.Contains(".focus()", script);
    }

    [Fact]
    public void AnonymousVisitor_IsOfferedSignInOnly()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Single(cut.FindAll("header.lp-nav a[href='/account/sign-in']"));
        Assert.Empty(cut.FindAll("header.lp-nav a[href='/account/sign-in?mode=register']"));
    }

    // #6836 (supersedes #6704/#6730's order) — wordmark, then «Викладачі», then the right group:
    // language | theme, then ONE icon key, rightmost. Order is the claim, so it is read from the DOM
    // rather than inferred from which elements exist.
    [Theory]
    [InlineData(false, "/account/sign-in")]
    [InlineData(true, "/me/feed")]
    public void Header_IsWordmarkThenTeachersThenSwitchersThenTheIconKeyLast(bool authenticated, string keyHref)
    {
        var cut = RenderLayout(authenticated);

        var inner = cut.Find("header.lp-nav .lp-nav-inner");
        var groups = inner.Children.ToArray();
        Assert.Equal(2, groups.Length);

        var start = groups[0].Children.Select(e => e.ClassList.Contains("lp-brand") ? "brand" : e.GetAttribute("href") ?? "?").ToArray();
        Assert.Equal(["brand", "/practitioners"], start);

        var end = groups[1].Children
            .Select(e => e.GetAttribute("href") ?? (e.ClassList.Contains("auth-lang-theme") ? "switchers" : "?"))
            .ToArray();
        Assert.Equal(["switchers", keyHref], end);
    }

    // #6836 — the keys are icons, so the accessible name is the only label a screen reader has: it must be
    // the existing PublicHeader string (never empty), and the glyph inside must not announce a second name.
    [Theory]
    [InlineData(false, "a.lp-nav-key[href='/account/sign-in']")]
    [InlineData(true, "a.lp-nav-key.lp-nav-app[href='/me/feed']")]
    public void IconKey_HasAnAccessibleNameAndADecorativeGlyph(bool authenticated, string selector)
    {
        var cut = RenderLayout(authenticated);

        var key = Assert.Single(cut.FindAll("header.lp-nav " + selector));
        Assert.False(string.IsNullOrWhiteSpace(key.GetAttribute("aria-label")));
        Assert.True(string.IsNullOrWhiteSpace(key.TextContent));
        var glyph = Assert.Single(key.QuerySelectorAll("svg"));
        Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
        Assert.False(glyph.HasAttribute("aria-label"));
    }

    [Fact]
    public void AuthenticatedVisitor_IsOfferedNeitherSignInNorRegister()
    {
        // A signed-in visitor reaches this layout mid-booking (/s/{slug}/book is [Authorize]);
        // «Увійти» is nonsense to them. The rest of the bar must survive the trim —
        // asserting only the absence would pass just as well on a banner that failed to render.
        var cut = RenderLayout(authenticated: true);

        Assert.Empty(cut.FindAll("header.lp-nav a[href^='/account/sign-in']"));
        Assert.Single(cut.FindAll("header.lp-nav a.lp-brand"));
        Assert.Single(cut.FindAll("header.lp-nav a[href='/practitioners']"));
        Assert.Single(cut.FindAll("header.lp-nav form.flow-lang-switch"));
        Assert.Single(cut.FindAll("header.lp-nav button[data-theme-toggle]"));
    }

    // #6696 — the wordmark goes to `/`, the marketing landing, so a signed-in visitor on /p/{slug} had no way
    // back into the app. The key takes the slot the sign-in key holds for an anonymous visitor: one key, chosen by who
    // is looking (a home icon since #6836).
    [Fact]
    public void AuthenticatedVisitor_IsOfferedTheWayBackIntoTheApp()
    {
        var cut = RenderLayout(authenticated: true);

        var key = Assert.Single(cut.FindAll("header.lp-nav a.lp-nav-app"));
        Assert.Equal("/me/feed", key.GetAttribute("href"));
        Assert.False(string.IsNullOrWhiteSpace(key.GetAttribute("aria-label")));
    }

    [Fact]
    public void AnonymousVisitor_IsNotOfferedTheAppKey()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Empty(cut.FindAll("header.lp-nav a.lp-nav-app"));
        Assert.Empty(cut.FindAll("header.lp-nav a[href='/me/feed']"));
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

    private static string FindLandingLayoutSourcePath() =>
        RepoFile("src/Web/FlowOS.Web/Components/Layout/LandingLayout.razor");

    private static string RepoFile(string relativePath)
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            var candidate = Path.Combine(current, relativePath);
            if (File.Exists(candidate))
                return candidate;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException($"Could not locate {relativePath}.");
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
