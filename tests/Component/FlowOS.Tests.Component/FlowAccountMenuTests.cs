using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #2609 — the header's single account trigger (page-canon §1, supersedes the flat
// logout/language/gear/theme row #2132 put here). Closed by default; opens on trigger click;
// contains exactly Settings + Sign out.
public sealed class FlowAccountMenuTests : FlowOSTestContext
{
    private IRenderedComponent<FlowAccountMenu> RenderMenu() =>
        Render<FlowAccountMenu>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.AriaLabel, "Account")
            .Add(c => c.SettingsLabel, "Settings")
            .Add(c => c.SignOutLabel, "Sign out"));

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
        Assert.Contains("/me/settings", cut.Find("a.fam-item").GetAttribute("href"));
        Assert.Contains("Sign out", cut.Find("form.fam-signout-form button").TextContent);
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

    [Fact]
    public void TriggerRendersAvatarWithGivenInitial()
    {
        var cut = RenderMenu();

        var avatar = cut.FindComponent<FlowAvatar>();
        Assert.Equal("D", avatar.Instance.FirstLetter);
        Assert.Empty(avatar.Instance.Disciplines); // neutral, no aura — page-canon §5a
    }
}
