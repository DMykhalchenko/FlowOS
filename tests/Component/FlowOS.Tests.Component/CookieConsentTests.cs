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
    public void AcceptAndReject_HaveEqualProminence_ManageIsTheGhost()
    {
        var cut = Render<CookieConsent>();

        var acceptAll = cut.Find("[data-cc-accept-all]");
        var reject = cut.Find("[data-cc-reject]");
        var manage = cut.Find("[data-cc-manage]");

        // Accept is the single lit primary; reject is a plain key of equal weight (NOT de-emphasised
        // into a ghost); only «Керувати» is the ghost. This is the blueprint's no-asymmetric-prominence
        // rule encoded so a later restyle that demotes reject fails here.
        Assert.Contains("cc-key-primary", acceptAll.ClassList);
        Assert.DoesNotContain("cc-key-ghost", reject.ClassList);
        Assert.DoesNotContain("cc-key-primary", reject.ClassList);
        Assert.Contains("cc-key-ghost", manage.ClassList);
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

        // Before the keys, not after: the document has to be reachable while the choice is being
        // made. Asserted as containment in the copy paragraph, which the markup places above .cc-keys.
        Assert.NotNull(cut.Find("[data-cc-notice] .cc-copy a[href=\"/privacy\"]"));
        var notice = cut.Find("[data-cc-notice]");
        var children = notice.Children.Select(c => c.ClassName ?? string.Empty).ToArray();
        Assert.True(
            Array.FindIndex(children, c => c.Contains("cc-copy")) <
            Array.FindIndex(children, c => c.Contains("cc-keys")));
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
