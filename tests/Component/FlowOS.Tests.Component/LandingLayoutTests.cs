using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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

        // #6693 — both languages are visible (EN | UA), not one cycle badge that reads as a label.
        Assert.Single(cut.FindAll("header.lp-nav form.flow-lang-switch"));
        Assert.Equal(2, cut.FindAll("header.lp-nav button.flow-lang-opt").Count);

        // Owner 2026-10-26 — the theme follows the system on the public surface: no switch in the bar or in the sheet. The positive halves
        // above are what make this absence mean something.
        Assert.Empty(cut.FindAll("button[data-theme-toggle]"));

        // D52-N4 — on a phone the language switch is in the menu sheet.
        Assert.Single(cut.FindAll(".lp-menu form.flow-lang-switch"));
    }

    // #3612 — the banner is the layout's, so every public page inherits identity and a way home.
    // Asserted on the LAYOUT with an arbitrary body: a page-level render would prove only that
    // whichever page was picked has a header, which is the state this issue was filed about.
    [Fact]
    public void Renders_The_Public_Banner_With_A_Way_Home()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/pricing");

        var cut = RenderLayout(authenticated: false);

        var brand = cut.Find("header.lp-nav a.lp-brand");
        Assert.Equal("/", brand.GetAttribute("href"));
        Assert.False(string.IsNullOrWhiteSpace(brand.GetAttribute("aria-label")));

        // Owner 2026-10-26 — «Викладачі» is not on the boards and leaves the bar; the catalogue is reached by «Знайти заняття» and the footer.
        Assert.Empty(cut.FindAll("header.lp-nav a[href='/practitioners']"));
        Assert.Single(cut.FindAll(".lp-footer-links a[href='/practitioners']"));
    }

    // #10476 — the guide index was an orphan (nothing linked to /guides), a signal search engines read as «unimportant»; the footer's community group names it, on every public page.
    [Fact]
    public void TheFooter_LinksTheGuideIndex_InTheCommunityGroup()
    {
        var cut = RenderLayout(authenticated: false);

        var link = Assert.Single(cut.FindAll(".lp-footer-links a[href='/guides']"));
        Assert.False(string.IsNullOrWhiteSpace(link.TextContent));
        Assert.Contains("lp-footer-community", link.ParentElement!.Id);
    }

    // #12823 (board LandingPhoneFooterCommunity) — «Партнерам» is in the community group too.
    [Fact]
    public void TheFooter_LinksThePartnersPage_InTheCommunityGroup()
    {
        var cut = RenderLayout(authenticated: false);

        var link = Assert.Single(cut.FindAll(".lp-footer-links a[href='/partners']"));
        Assert.Contains("lp-footer-community", link.ParentElement!.Id);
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
        Assert.Empty(cut.FindAll("header.lp-nav a[href*='register']"));
    }

    // #6836 (supersedes #6704/#6730's order) — wordmark, then «Викладачі», then the right group:
    // language | theme, then ONE icon key, rightmost. Order is the claim, so it is read from the DOM
    // rather than inferred from which elements exist.
    [Theory]
    [InlineData(false, "/account/sign-in")]
    [InlineData(true, "/me/feed")]
    public void Header_IsWordmarkThenTheSectionLinksThenLanguageThenTheKeyThenTheBurger(bool authenticated, string keyHref)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/pricing");

        var cut = RenderLayout(authenticated);

        var inner = cut.Find("header.lp-nav .lp-nav-inner");
        var groups = inner.Children.ToArray();
        Assert.Equal(4, groups.Length);

        // #8850 — «‹» (hidden until js/public-back.js finds a FlowOS page behind) leads the bar, ahead of the wordmark.
        Assert.True(groups[0].HasAttribute("data-pub-back"));
        Assert.True(groups[0].HasAttribute("hidden"));
        Assert.Contains("lp-brand", groups[1].ClassList);
        Assert.Equal("nav", groups[2].TagName.ToLowerInvariant());
        Assert.Equal(["/#lp-role-teacher", "/#lp-role-space", "/#lp-role-student", "/#lp-tools", "/pricing"],
            groups[2].Children.Select(e => e.GetAttribute("href")!).ToArray());

        var end = groups[3].Children
            .Select(e => e.GetAttribute("href") ?? (e.ClassList.Contains("lp-nav-lang") ? "language" : e.HasAttribute("data-lp-menu-toggle") ? "burger" : "?"))
            .ToArray();
        Assert.Equal(["language", keyHref, "burger"], end);
    }

    // Owner 2026-10-26 — the wordmark is absent only on `/`, whose hero carries the logo; every other public page keeps the name and the way home.
    [Theory]
    [InlineData("http://localhost/", false)]
    [InlineData("http://localhost/?utm_source=ad#lp-tools", false)]
    [InlineData("http://localhost/pricing", true)]
    [InlineData("http://localhost/p/mira", true)]
    [InlineData("http://localhost/practitioners", true)]
    public void TheWordmark_IsAbsentOnTheLandingOnly(string url, bool hasBrand)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        var cut = RenderLayout(authenticated: false);

        Assert.Equal(hasBrand ? 1 : 0, cut.FindAll("header.lp-nav a.lp-brand").Count);
        // #8850 — the landing has nothing to go back to inside FlowOS in its hero; every other public bar carries the «‹».
        Assert.Equal(hasBrand ? 1 : 0, cut.FindAll("header.lp-nav [data-pub-back]").Count);
        // The bar itself is drawn either way: the links and the key are the positive half of «no wordmark».
        Assert.Equal(5, cut.FindAll("header.lp-nav .lp-nav-links a").Count);
        Assert.Single(cut.FindAll("header.lp-nav a.lp-nav-signin"));
    }

    // D52-N4 — the phone menu: the same items as the bar, closed and inert in the page, opened by a button that names what it controls.
    [Theory]
    [InlineData(false, "/account/sign-in")]
    [InlineData(true, "/me/feed")]
    public void TheMenuSheet_HoldsTheSameItems_IsClosedAndInert_AndTheBurgerNamesIt(bool authenticated, string keyHref)
    {
        var cut = RenderLayout(authenticated);

        var menu = cut.Find("#lp-menu");
        Assert.True(menu.HasAttribute("inert"));
        Assert.Equal("false", menu.GetAttribute("data-open"));

        var barLinks = cut.FindAll("header.lp-nav .lp-nav-links a").Select(a => a.GetAttribute("href")).ToArray();
        var sheetLinks = cut.FindAll("#lp-menu .lp-menu-item").Select(a => a.GetAttribute("href")).ToArray();
        Assert.Equal(barLinks, sheetLinks);
        Assert.Equal(keyHref, cut.Find("#lp-menu a.lp-menu-key").GetAttribute("href"));

        var burger = cut.Find("header.lp-nav button[data-lp-menu-toggle]");
        Assert.Equal("lp-menu", burger.GetAttribute("aria-controls"));
        Assert.Equal("false", burger.GetAttribute("aria-expanded"));
        Assert.False(string.IsNullOrWhiteSpace(burger.GetAttribute("aria-label")));
        Assert.NotEqual(burger.GetAttribute("data-label-open"), burger.GetAttribute("data-label-close"));

        var dialog = cut.Find("#lp-menu section[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
    }

    // No dead anchors (owner 2026-10-26): every `/#…` the bar and the sheet link to is an id on the landing, and «Напрями» is not listed
    // until its section is built (#7687). Read off the rendered landing, so a section that is renamed or removed fails here.
    [Fact]
    public void EveryLandingAnchorInTheNav_IsAnIdOnTheLanding()
    {
        var nav = RenderLayout(authenticated: false);
        var fragments = nav.FindAll("header.lp-nav .lp-nav-links a")
            .Select(a => a.GetAttribute("href")!)
            .Where(h => h.StartsWith("/#", StringComparison.Ordinal))
            .Select(h => h[2..])
            .ToArray();
        Assert.NotEmpty(fragments);

        var landing = Render<FlowOS.Web.Components.Pages.Home>();
        var ids = landing.FindAll("[id]").Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

        Assert.All(fragments, f => Assert.Contains(f, ids));
        Assert.DoesNotContain(landing.FindAll("a[href='/#lp-directions']"), _ => true);
    }

    // #6836 — the signed-in key is an icon, so the accessible name is the only label a screen reader has: it must be
    // the existing PublicHeader string (never empty), and the glyph inside must not announce a second name.
    [Fact]
    public void AppKey_HasAnAccessibleNameAndADecorativeGlyph()
    {
        var cut = RenderLayout(authenticated: true);

        var key = Assert.Single(cut.FindAll("header.lp-nav a.lp-nav-key.lp-nav-app[href='/me/feed']"));
        Assert.False(string.IsNullOrWhiteSpace(key.GetAttribute("aria-label")));
        Assert.True(string.IsNullOrWhiteSpace(key.TextContent));
        var glyph = Assert.Single(key.QuerySelectorAll("svg"));
        Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
        Assert.False(glyph.HasAttribute("aria-label"));
    }

    // #8453 — the anonymous key is the boards' text pill «Увійти»: its own text is the name, and it carries no glyph.
    [Fact]
    public void SignInKey_IsATextPill_WithItsOwnVisibleName()
    {
        var cut = RenderLayout(authenticated: false);

        var key = Assert.Single(cut.FindAll("header.lp-nav a.lp-nav-key.lp-nav-signin[href='/account/sign-in']"));
        Assert.False(string.IsNullOrWhiteSpace(key.TextContent));
        Assert.Empty(key.QuerySelectorAll("svg"));
    }

    [Fact]
    public void AuthenticatedVisitor_IsOfferedNeitherSignInNorRegister()
    {
        // A signed-in visitor reaches this layout mid-booking (/s/{slug}/book is [Authorize]);
        // «Увійти» is nonsense to them. The rest of the bar must survive the trim —
        // asserting only the absence would pass just as well on a banner that failed to render.
        var cut = RenderLayout(authenticated: true);

        Assert.Empty(cut.FindAll("header.lp-nav a[href^='/account/sign-in']"));
        Assert.Equal(5, cut.FindAll("header.lp-nav .lp-nav-links a").Count);
        Assert.Single(cut.FindAll("header.lp-nav form.flow-lang-switch"));
        Assert.Single(cut.FindAll("header.lp-nav button[data-lp-menu-toggle]"));
        Assert.Empty(cut.FindAll("button[data-theme-toggle]"));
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

    // #6975 — the footer moved from Home.razor into this layout (page-canon §8), so its grouping
    // guarantees are the LAYOUT's now, asserted here with an arbitrary body — a page-level render
    // (Render<Home>()) no longer includes the footer at all. Mirrors how #3612 moved the banner tests.
    [Fact]
    public void Footer_LinksAreGroupedIntoLabelledClusters()
    {
        var cut = RenderLayout(authenticated: false);

        var groups = cut.FindAll(".lp-footer-links .lp-footer-group");
        Assert.Equal(4, groups.Count);

        // Each cluster carries BOTH a visible title and an accessible name. A cluster labelled only
        // visually is not grouped for a screen reader, which is most of the point of grouping.
        Assert.All(groups, g =>
        {
            Assert.Equal("NAV", g.NodeName);
            Assert.False(string.IsNullOrWhiteSpace(g.GetAttribute("aria-label")));
            Assert.False(string.IsNullOrWhiteSpace(g.QuerySelector(".lp-label--nav")?.TextContent));
        });
    }

    [Fact]
    public void Footer_HasNoNonDestinationClusterMember()
    {
        var cut = RenderLayout(authenticated: false);

        var footer = cut.Find("footer.lp-footer");
        Assert.Empty(footer.QuerySelectorAll("[data-coming-soon]"));

        foreach (var member in footer.QuerySelectorAll(".lp-footer-group .lp-link"))
        {
            // The cookie manager is the one deliberate non-<a>: it opens the consent manager in place
            // (component-canon §12), so it is a real control, not a dead link.
            if (member.NodeName == "BUTTON")
            {
                Assert.True(member.HasAttribute("data-cc-open"));
                continue;
            }

            var href = member.GetAttribute("href");
            // #6975 — also reject a BARE same-page fragment (`#lp-faq-title`): on the shared layout the
            // footer renders on every public page, where a `/`-only anchor scrolls nowhere. An absolute
            // `/#…` is a real destination and passes.
            Assert.False(string.IsNullOrWhiteSpace(href) || href == "#" || href!.StartsWith("#"),
                $"Footer cluster member '{member.TextContent.Trim()}' is a dead anchor (bare fragment or no href).");
        }
    }

    // #9105 — on a phone the four groups are an accordion, collapsed by default (boards LandingPhoneFooter / LandingPhoneFooterOpen). The state is
    // `aria-expanded` on a real button, and each button names the panel it controls, so a screen reader and the CSS read the same fact.
    [Fact]
    public void Footer_EachGroupIsACollapsedToggle_ThatControlsItsOwnPanelOfLinks()
    {
        var cut = RenderLayout(authenticated: false);

        var groups = cut.FindAll(".lp-footer-links .lp-footer-group");
        Assert.Equal(4, groups.Count);
        Assert.All(groups, g =>
        {
            var toggle = g.QuerySelector("button.lp-footer-toggle[data-lp-footer-toggle]");
            Assert.NotNull(toggle);
            Assert.Equal("false", toggle.GetAttribute("aria-expanded"));

            var panel = g.QuerySelector("#" + toggle.GetAttribute("aria-controls"));
            Assert.NotNull(panel);
            Assert.Contains("lp-footer-panel", panel.ClassName);
            Assert.NotEmpty(panel.QuerySelectorAll(".lp-link"));
            Assert.Empty(toggle.QuerySelectorAll(".lp-link"));
        });
        Assert.Equal(4, groups.Select(g => g.QuerySelector("button")!.GetAttribute("aria-controls")).Distinct().Count());
    }

    // #6975 / page-canon §8 — the footer now reaches authenticated visitors on public pages, so (like
    // the header key) it offers them neither sign-in nor register, while keeping everything else.
    [Fact]
    public void Footer_HidesSignInAndRegister_WhenAuthenticated()
    {
        var cut = RenderLayout(authenticated: true);

        var footer = cut.Find("footer.lp-footer");
        Assert.Empty(footer.QuerySelectorAll("a[href='/account/sign-in']"));
        Assert.Empty(footer.QuerySelectorAll("a[href*='mode=register']"));
        // the rest of the footer — including the feedback entry — is unchanged.
        Assert.Single(footer.QuerySelectorAll(".lp-footer-links a[href='/feedback']"));
        Assert.Single(footer.QuerySelectorAll(".lp-footer-links a[href='/pricing']"));
    }

    [Fact]
    public void Footer_ReachesEveryDestinationExactlyOnce()
    {
        var cut = RenderLayout(authenticated: false);

        var hrefs = cut.FindAll("footer.lp-footer .lp-footer-group a[href]")
            .Select(a => a.GetAttribute("href")!)
            .ToArray();

        Assert.Equal(15, hrefs.Length);
        Assert.Equal(hrefs.Length, hrefs.Distinct(StringComparer.Ordinal).Count());
    }

    // #6975 — the point of the move: the feedback entry must be reachable from the footer on EVERY
    // public page, not only `/`. Asserted on the layout with an arbitrary (non-Home) body.
    [Fact]
    public void Footer_CarriesTheFeedbackEntry_OnEveryPublicPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/practitioners");

        var cut = RenderLayout(authenticated: false);

        Assert.Single(cut.FindAll(".lp-footer-links a[href='/feedback']"));
        Assert.Single(cut.FindAll(".lp-footer-line a[href='/feedback']"));
    }

    // #5194 — the footer's acquirer trust mark reads PlatformBilling:Provider (ADR-0020): it shows the
    // LiqPay mark only when LiqPay is the configured acquirer, and nothing (never a stale/false mark)
    // otherwise. Moved here from HomeFooterPaymentMarkTests with the footer (#6975).
    [Fact]
    public void Footer_LiqPayConfigured_ShowsTheLiqPayMark()
    {
        WireUpAcquirer(PlatformBillingProviders.LiqPay);

        var cut = RenderLayout(authenticated: false);

        Assert.Single(cut.FindAll(".lp-footer-marks"));
        Assert.Contains("https://www.liqpay.ua", cut.Markup);
    }

    [Fact]
    public void Footer_MonobankConfigured_ShowsNoMark_RatherThanTheStaleLiqPayOne()
    {
        WireUpAcquirer(PlatformBillingProviders.Monobank);

        var cut = RenderLayout(authenticated: false);

        Assert.Empty(cut.FindAll(".lp-footer-marks"));
        Assert.DoesNotContain("liqpay", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #1042 — the landing identity is the FlowWordmark SVG (aria-label "FlowOS"), never a kanji seal.
    // The wordmark is layout chrome — the header brand and (since #6975) the footer brand — so it is
    // asserted here; Home's own body renders none.
    [Fact]
    public void RendersTheFlowWordmark_NotAKanjiSeal()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.DoesNotContain("忍", cut.Markup);
        var marks = cut.FindAll("svg.flow-wordmark");
        Assert.NotEmpty(marks);
        Assert.All(marks, m => Assert.Equal("FlowOS", m.GetAttribute("aria-label")));
    }

    // last registration wins (FlowOSTestContext's default is an empty Configure) — set the acquirer
    // before rendering so the footer's mark reads it.
    private void WireUpAcquirer(string provider) =>
        Services.AddSingleton<IOptions<PlatformBillingOptions>>(
            Options.Create(new PlatformBillingOptions { Provider = provider }));

    private static string FindLandingLayoutSourcePath() =>
        RepoFile("src/Web/FlowOS.Web.UI/Components/Layout/LandingLayout.razor");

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

    // #7533 (D32-L1) — the cookie notice is mounted only where the GTM container is set, so the footer's way back into its manager is too:
    // without a container the button would open nothing.
    [Theory]
    [InlineData("GTM-TEST1", 1)]
    [InlineData("", 0)]
    public void TheFooter_OffersTheCookieManager_OnlyWhereTheGtmContainerIsSet(string container, int expected)
    {
        Services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Analytics:Gtm:ContainerId"] = container })
                .Build());

        var cut = RenderLayout(authenticated: false);

        Assert.Equal(expected, cut.FindAll(".lp-footer-links button[data-cc-open]").Count);
        Assert.Equal(expected, cut.FindAll(".lp-footer-line button[data-cc-open]").Count);
    }

    // #11998 (board DeskLandingFooter) — from 1024px the footer is one line: the legal words and «Контакти», the accounts under them, and a
    // quiet line of the phone groups' links the line does not show, in the board's order. The product links stay out: the header holds them.
    [Fact]
    public void TheDesktopLine_CarriesTheBoardsLinks_InTheBoardsOrder()
    {
        var cut = RenderLayout(authenticated: false);

        var rows = cut.FindAll(".lp-footer-line .lp-footer-row");
        Assert.Equal(2, rows.Count);
        Assert.Equal(["/terms", "/privacy", "/offer", "/refund-policy", "/contacts"], Hrefs(rows[0]));
        Assert.Contains("lp-footer-row--quiet", rows[1].ClassName);
        Assert.Equal(["/#lp-faq-title", "/practitioners", "/guides", "/help", "/partners", "/bring-flowos", "/feedback"], Hrefs(rows[1]));
        Assert.All(rows.SelectMany(r => r.QuerySelectorAll(".lp-link")), l => Assert.False(string.IsNullOrWhiteSpace(l.TextContent)));
        Assert.Empty(cut.FindAll(".lp-footer-line a[href='/pricing'], .lp-footer-line a[href='/account/sign-in']"));
    }

    // #11998 — the accounts are the line's second row, in the configured order, and the row is absent when no account is set.
    [Fact]
    public void TheDesktopLine_ListsTheConfiguredAccounts_AsItsSecondRow()
    {
        Services.Configure<FlowOS.Web.Platform.PublicSocialLinksOptions>(o =>
        {
            o.LinkedIn = "https://www.linkedin.com/company/flowos";
            o.YouTube = "https://www.youtube.com/@flowos";
        });

        var cut = RenderLayout(authenticated: false);

        var rows = cut.FindAll(".lp-footer-line .lp-footer-row");
        Assert.Equal(3, rows.Count);
        Assert.Equal(["https://www.linkedin.com/company/flowos", "https://www.youtube.com/@flowos"], Hrefs(rows[1]));
        Assert.Equal(["LinkedIn", "YouTube"], rows[1].QuerySelectorAll("a").Select(a => a.TextContent.Trim()).ToArray());
    }

    private static string[] Hrefs(AngleSharp.Dom.IElement row) =>
        row.QuerySelectorAll("a[href]").Select(a => a.GetAttribute("href")!).ToArray();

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
