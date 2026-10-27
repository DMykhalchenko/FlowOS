using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2609 — the header's account trigger (page-canon §1). D46-N2 / DEC-349 (#7655) turned it from a popover into a
// LINK to «Акаунт»: the rows it held (Налаштування, Pro, the platform door, Вийти) are AccountPageTests's now.
public sealed class FlowAccountMenuTests : FlowOSTestContext
{
    private IRenderedComponent<FlowAccountMenu> RenderMenu(string initial = "D") => Render<FlowAccountMenu>(p => p
        .Add(c => c.AriaLabel, "Account")
        .Add(c => c.AvatarInitial, initial));

    [Fact]
    public void Trigger_IsALinkToTheAccountScreen_NotAMenu()
    {
        var cut = RenderMenu();

        var trigger = cut.Find("a.fam-trigger");
        Assert.Equal("/me/account", trigger.GetAttribute("href"));
        Assert.Equal("Account", trigger.GetAttribute("aria-label"));
        Assert.Null(trigger.GetAttribute("aria-haspopup"));
        Assert.Null(trigger.GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".fam-panel, .fam-catch, button.fam-trigger"));
    }

    // D52-N12 (#8861): with the «Меню» panel on (both release flags) the avatar asks for the person's SHEET, not a page.
    [Fact]
    public void WithThePanelOn_TheTriggerLeadsToThePersonsSheet()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellDesktopRail,
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));

        var cut = RenderMenu();

        Assert.Equal("/me/feed?menu=me", cut.Find("a.fam-trigger").GetAttribute("href"));
    }

    // The account items left the avatar: nothing a popover used to carry is rendered here any more.
    [Fact]
    public void NoAccountRows_RenderInTheHeaderAnyMore()
    {
        var cut = RenderMenu();

        Assert.Empty(cut.FindAll("form[action='/account/logout'], a[href='/settings'], a[href^='/platform']"));
    }

    // D12-Q40 — a disc with the initial on it; the link's aria-label names it, the glyph is decoration.
    [Fact]
    public void Trigger_IsAnInitialOnADisc_NotARoleIcon()
    {
        var cut = RenderMenu("D");

        var initial = cut.Find(".fam-trigger-crest .fam-initial");
        Assert.Equal("D", initial.TextContent);
        Assert.Equal("true", initial.GetAttribute("aria-hidden"));
        Assert.Empty(cut.FindAll(".fam-trigger-crest svg"));
    }

    [Fact]
    public void WithAPhoto_TheDiscShowsThePhoto_AndNoInitial()
    {
        var cut = Render<FlowAccountMenu>(p => p
            .Add(c => c.AriaLabel, "Account")
            .Add(c => c.AvatarInitial, "D")
            .Add(c => c.AvatarSrc, "/media/abc"));

        Assert.Equal("/media/abc", cut.Find(".fam-trigger-crest img.fam-photo").GetAttribute("src"));
        Assert.Empty(cut.FindAll(".fam-initial"));
    }

    [Fact]
    public void OffTheAccountRoute_TheAvatarIsNotMarkedCurrent()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed");

        var cut = RenderMenu();

        Assert.Null(cut.Find("a.fam-trigger").GetAttribute("aria-current"));
    }

    [Fact]
    public void OnTheAccountRoute_TheAvatarCarriesAriaCurrentPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/account");

        var cut = RenderMenu();

        Assert.Equal("page", cut.Find("a.fam-trigger").GetAttribute("aria-current"));
    }

    [Fact]
    public void AriaCurrent_FollowsNavigationIntoAndOutOfTheAccountRoute()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/feed");
        var cut = RenderMenu();

        cut.InvokeAsync(() => nav.NavigateTo("/me/account"));
        Assert.Equal("page", cut.Find("a.fam-trigger").GetAttribute("aria-current"));

        cut.InvokeAsync(() => nav.NavigateTo("/me/feed"));
        Assert.Null(cut.Find("a.fam-trigger").GetAttribute("aria-current"));
    }
}
