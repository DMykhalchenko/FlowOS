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
        var essential = cut.Find(".cc-switch.cc-switch-locked");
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
