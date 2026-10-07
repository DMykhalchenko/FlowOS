using System.Security.Claims;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2609 — the header's account trigger (page-canon §1). #7053 narrowed it to the ACCOUNT: Settings, the gated
// Pro / platform rows and Sign out. The facet switch and activation rows are FlowRoleBadgeTests's; Профіль and
// Зворотній зв'язок are LauncherSheetTests's.
public sealed class FlowAccountMenuTests : FlowOSTestContext
{
    private IRenderedComponent<FlowAccountMenu> RenderMenu(
        IReadOnlyList<PlatformLink>? platformLinks = null,
        string? proUpgradeHref = null) => Render<FlowAccountMenu>(p => p
            .Add(c => c.AriaLabel, "Account")
            .Add(c => c.SettingsLabel, "Settings")
            .Add(c => c.SignOutLabel, "Sign out")
            .Add(c => c.PlatformLinks, platformLinks ?? [])
            .Add(c => c.ProUpgradeHref, proUpgradeHref)
            .Add(c => c.ProUpgradeLabel, "Unlock Pro"));

    [Fact]
    public void ClosedByDefault_NoPanelRendered()
    {
        var cut = RenderMenu();

        Assert.Empty(cut.FindAll(".fam-panel"));
        Assert.Equal("false", cut.Find(".fam-trigger").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void TriggerClick_OpensPanel_WithSettingsAndSignOut()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        Assert.Equal("true", cut.Find(".fam-trigger").GetAttribute("aria-expanded"));
        var panel = cut.Find(".fam-panel");
        Assert.Equal("menu", panel.GetAttribute("role"));
        Assert.Contains(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") == "/settings");
        Assert.Contains("Sign out", cut.Find("form.fam-signout-form button").TextContent);
    }

    // #2908 — ONE «Налаштування» entry. Since #6951 (epic #6941) its destination is the unified /settings tree for
    // EVERY facet: the three per-facet rings are redirects, and the tree shows the sections of the ACTIVE facet
    // itself — so the entry no longer routes by facet, and there is still no second «Налаштування студії» entry
    // (#2842's split by audience is retired; the owner boundary lives inside the tree as sections).
    [Fact]
    public void SettingsEntry_IsTheOneUnifiedRoute()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        var settingsLinks = cut.FindAll("a.fam-item").Where(a => a.GetAttribute("href")!.Contains("settings")).ToList();
        Assert.Single(settingsLinks);                                   // one entry, not two
        Assert.Equal("/settings", settingsLinks[0].GetAttribute("href"));
        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") is "/admin/settings" or "/me/settings" or "/practitioner/settings");
    }

    // #6490 — «Розблокувати Pro», null hides the row (a Pro tenant, a non-Host facet, or no tenant at
    // all — MainLayout resolves this, the component just renders). Asserts the actual href value, not
    // just that a row with the icon exists — this is the exact regression a `ProUpgradeHref="_proUpgradeHref"`
    // typo (missing `@`) would have shipped undetected: bUnit renders that literal string as a real,
    // non-null href, so only checking presence would have stayed green.
    [Fact]
    public void ProUpgradeHref_Null_RendersNoRow()
    {
        var cut = RenderMenu(proUpgradeHref: null);

        cut.Find(".fam-trigger").Click();

        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") == "/admin/settings/billing/plans");
        Assert.DoesNotContain(cut.FindAll(".s-crest svg"), svg => svg.GetAttribute("aria-label") == "crown");
    }

    [Fact]
    public void ProUpgradeHref_Set_RendersRowWithThatExactHref_BetweenSettingsAndPlatformLinks()
    {
        var links = new List<PlatformLink> { new("/platform/legal", "Legal documents", "content") };
        var cut = RenderMenu(proUpgradeHref: "/admin/settings/billing/plans", platformLinks: links);

        cut.Find(".fam-trigger").Click();

        var proRow = cut.FindAll("a.fam-item").Single(a => a.GetAttribute("href") == "/admin/settings/billing/plans");
        Assert.Contains("Unlock Pro", proRow.TextContent);
        Assert.Equal("crown", proRow.QuerySelector("svg")!.GetAttribute("aria-label"));

        var items = cut.FindAll("a.fam-item, form.fam-signout-form").ToList();
        var settingsIndex = items.FindIndex(e => e.GetAttribute("href")?.Contains("settings") == true && e.GetAttribute("href") != "/admin/settings/billing/plans");
        var proIndex = items.FindIndex(e => e.GetAttribute("href") == "/admin/settings/billing/plans");
        var legalIndex = items.FindIndex(e => e.GetAttribute("href") == "/platform/legal");
        Assert.True(settingsIndex < proIndex);
        Assert.True(proIndex < legalIndex);
    }

    // #5612 — the /platform/* routes, gated by the PlatformLinks parameter (empty = not a platform
    // admin). Absence case: no rows, no hairline either side.
    [Fact]
    public void NoPlatformLinks_RendersNoPlatformRows()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href")!.StartsWith("/platform/"));
    }

    // Presence case: every configured link renders as its own row, between Settings and Sign out.
    [Fact]
    public void PlatformLinks_RenderBetweenSettingsAndSignOut()
    {
        var links = new List<PlatformLink>
        {
            new("/platform/legal", "Legal documents", "content"),
            new("/platform/privacy-requests", "Privacy requests", "lock"),
        };
        var cut = RenderMenu(platformLinks: links);

        cut.Find(".fam-trigger").Click();

        var items = cut.FindAll("a.fam-item, form.fam-signout-form").ToList();
        var settingsIndex = items.FindIndex(e => e.GetAttribute("href")?.Contains("settings") == true);
        var legalIndex = items.FindIndex(e => e.GetAttribute("href") == "/platform/legal");
        var privacyIndex = items.FindIndex(e => e.GetAttribute("href") == "/platform/privacy-requests");
        var signOutIndex = items.FindIndex(e => e.TagName == "FORM");

        Assert.True(settingsIndex < legalIndex);
        Assert.True(legalIndex < privacyIndex);
        Assert.True(privacyIndex < signOutIndex);

        var legalLink = cut.FindAll("a.fam-item").Single(a => a.GetAttribute("href") == "/platform/legal");
        Assert.Contains("Legal documents", legalLink.TextContent);
    }

    // #7053 — the trigger is the person's own FlowAvatar (initial or photo), not a role icon: the role is
    // named by the badge at the other end of the bar.
    [Fact]
    public void Trigger_IsThePersonsAvatar_NotARoleIcon()
    {
        var cut = Render<FlowAccountMenu>(p => p
            .Add(c => c.AriaLabel, "Account")
            .Add(c => c.SettingsLabel, "Settings")
            .Add(c => c.SignOutLabel, "Sign out")
            .Add(c => c.ProUpgradeLabel, "Unlock Pro")
            .Add(c => c.AvatarInitial, "D"));

        Assert.Equal("D", cut.Find(".fam-trigger-crest svg").GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".fam-trigger-crest svg[aria-label^='role-']"));
        Assert.Empty(cut.FindAll(".fam-header"));
    }

    [Fact]
    public void NoSwitchOrActivationRows_RenderInTheAccountMenu()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        Assert.Empty(cut.FindAll("form[action='/account/activate-teacher']"));
        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") is "/me/feedback" or "/me/profile" or "/practitioner/profile");
    }

    [Fact]
    public void TriggerClickTwice_ClosesPanel()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();
        cut.Find(".fam-trigger").Click();

        Assert.Empty(cut.FindAll(".fam-panel"));
    }

    [Fact]
    public void CatchClick_ClosesPanel()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();
        cut.Find(".fam-catch").Click();

        Assert.Empty(cut.FindAll(".fam-panel"));
    }
}
