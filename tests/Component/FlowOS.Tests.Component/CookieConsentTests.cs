using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #3340 — cookie-consent notice (component-canon §12). These assert the canon INVARIANTS at the
// markup level, which is where a regression would land: default-denied (nothing pre-checked), the
// essential category locked-on, equal accept/reject prominence (no dark pattern), and the data-cc-*
// hooks consent.js needs to wire behaviour. The show/hide + persistence logic lives in consent.js and
// is verified live (cdpshot/claims), not here.
public sealed class CookieConsentTests : FlowOSTestContext
{
    [Fact]
    public void Section_IsHiddenByDefault_ShownOnlyByConsentJs()
    {
        var cut = Render<CookieConsent>();

        var section = cut.Find("section[data-cookie-consent]");
        // Rendered hidden — consent.js reveals it on first visit / re-open; a page that loads before a
        // decision must not flash the banner, and must fire no gated tag.
        Assert.True(section.HasAttribute("hidden"));
        Assert.Equal("region", section.GetAttribute("role"));
    }

    // #11335 — inside the app the same markup is the manager alone: consent.js reads this attribute to skip the first-visit notice. The marketing mount carries none.
    [Fact]
    public void ManagerOnly_MarksTheSection_AndTheDefaultMountDoesNot()
    {
        var managerOnly = Render<CookieConsent>(p => p.Add(c => c.ManagerOnly, true));
        var normal = Render<CookieConsent>();

        Assert.Equal("true", managerOnly.Find("section[data-cookie-consent]").GetAttribute("data-cc-manager-only"));
        Assert.False(normal.Find("section[data-cookie-consent]").HasAttribute("data-cc-manager-only"));
        Assert.NotNull(managerOnly.Find("[data-cc-manager]"));
        Assert.NotNull(managerOnly.Find("[data-cc-save]"));
    }

    // DEC-289 item 5 (D31-L1, #7521) — every switch is named by the caption of its own row, so a screen reader says «Analytics» and not «switch».
    [Fact]
    public void EverySwitch_IsNamedByTheCaptionOfItsRow()
    {
        var cut = Render<CookieConsent>();

        var rows = cut.FindAll(".cc-row");
        Assert.Equal(3, rows.Count);
        foreach (var row in rows)
        {
            var caption = row.QuerySelector(".cc-row-name")!.TextContent.Trim();
            var toggle = row.QuerySelector("[role=switch]")!;
            Assert.False(string.IsNullOrWhiteSpace(caption));
            Assert.Equal(caption, toggle.GetAttribute("aria-label"));
        }
    }

    [Fact]
    public void AnalyticsAndMarketing_AreNotPreChecked()
    {
        var cut = Render<CookieConsent>();

        var analytics = cut.Find("[data-cc-toggle=\"analytics\"]");
        var marketing = cut.Find("[data-cc-toggle=\"marketing\"]");

        Assert.Equal("false", analytics.GetAttribute("aria-checked"));
        Assert.Equal("false", marketing.GetAttribute("aria-checked"));
        // No dark pattern: an off toggle never carries the on-state class either.
        Assert.DoesNotContain("on", analytics.ClassList);
        Assert.DoesNotContain("on", marketing.ClassList);
    }

    [Fact]
    public void EssentialCategory_IsOnAndCannotBeToggledOff()
    {
        var cut = Render<CookieConsent>();

        // The essential switch is the one without a data-cc-toggle hook (consent.js never flips it).
        var essential = cut.Find(".flow-switch[data-locked=true]");
        Assert.Equal("true", essential.GetAttribute("aria-checked"));
        Assert.True(essential.HasAttribute("disabled"));
        Assert.Equal("true", essential.GetAttribute("aria-disabled"));
        Assert.False(essential.HasAttribute("data-cc-toggle"));
    }

    [Fact]
    public void AcceptAndReject_AreTwoKeysOfOneWeight_NeitherLitNorPreSelected_ManageIsALink()
    {
        var cut = Render<CookieConsent>();

        var keys = cut.FindAll("[data-cc-notice] .cc-keys > button");
        var reject = cut.Find("[data-cc-notice] [data-cc-reject]");
        var acceptAll = cut.Find("[data-cc-notice] [data-cc-accept-all]");

        // #7533 (D32-L1): the two keys carry the SAME class list — one rule styles both, so neither can be heavier — and neither is the
        // lit primary. Not pre-selected: no pressed/checked/selected state, no autofocus. «Лише потрібні» stands first, as on the board.
        Assert.Equal(2, keys.Count);
        Assert.Same(reject.ParentElement, acceptAll.ParentElement);
        Assert.Equal(reject.ClassName, acceptAll.ClassName);
        Assert.DoesNotContain("cc-key-primary", acceptAll.ClassList);
        Assert.Equal("Only necessary", reject.TextContent.Trim());
        Assert.Equal("Allow all", acceptAll.TextContent.Trim());
        Assert.Equal(reject, keys[0]);
        foreach (var key in keys)
        {
            Assert.False(key.HasAttribute("aria-pressed") || key.HasAttribute("aria-checked") || key.HasAttribute("autofocus") || key.HasAttribute("disabled"));
        }

        // «Налаштувати» is a link of the row under the keys, with the privacy policy — not a third key.
        var links = cut.FindAll("[data-cc-notice] .cc-links > .cc-link");
        Assert.Equal(2, links.Count);
        Assert.NotNull(links[0].GetAttribute("data-cc-manage"));
        Assert.Equal("/privacy", links[1].GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-cc-notice] .cc-key-ghost"));
    }

    // #3552 — the notice asserted terms the visitor could not read. Both surfaces are asserted
    // SEPARATELY on purpose: the manager is also reached by re-entry (flowosConsent.open() from the
    // footer / settings row) with the notice never rendered, so one shared link would leave the
    // returning visitor with none — and a single `Find("a[href='/privacy']")` would pass anyway.
    [Fact]
    public void CollapsedNotice_LinksThePrivacyPolicy()
    {
        var cut = Render<CookieConsent>();

        var link = cut.Find("[data-cc-notice] a[href=\"/privacy\"]");
        Assert.False(string.IsNullOrWhiteSpace(link.TextContent));

        // #7533: on the board the policy sits in the row of links UNDER the keys — on the same screen as the choice (#3552),
        // so the document is reachable while the choice is being made.
        Assert.NotNull(cut.Find("[data-cc-notice] .cc-links a[href=\"/privacy\"]"));
    }

    [Fact]
    public void CategoryManager_LinksThePrivacyPolicy_OnTheReEntryPath()
    {
        var cut = Render<CookieConsent>();

        var link = cut.Find("[data-cc-manager] a[href=\"/privacy\"]");
        Assert.False(string.IsNullOrWhiteSpace(link.TextContent));
    }

    // The control for the two above: this component links exactly the privacy document and nothing
    // else, so a selector that matched anything (or a stray link added later) fails here rather than
    // making the assertions above pass for the wrong reason.
    [Fact]
    public void NoOtherLink_IsRendered()
    {
        var cut = Render<CookieConsent>();

        var hrefs = cut.FindAll("a[href]").Select(a => a.GetAttribute("href")).ToArray();
        Assert.Equal(new[] { "/privacy", "/privacy" }, hrefs);
    }

    [Fact]
    public void AllConsentJsHooks_ArePresent()
    {
        var cut = Render<CookieConsent>();

        Assert.NotNull(cut.Find("[data-cc-accept-all]"));
        Assert.NotNull(cut.Find("[data-cc-reject]"));
        Assert.NotNull(cut.Find("[data-cc-manage]"));
        Assert.NotNull(cut.Find("[data-cc-save]"));
        Assert.NotNull(cut.Find("[data-cc-notice]"));
        Assert.NotNull(cut.Find("[data-cc-manager]"));
    }
}
