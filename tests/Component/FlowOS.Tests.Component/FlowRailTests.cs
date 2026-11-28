// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// P0 «Оболочка» (owner 2026-10-21, D46-N5): the desktop rail — behind Release.Shell.DesktopRail. Whether the rail is DRAWN is CSS (from 1024 px); what these tests pin is what the markup holds and that
// the flag gates it: dark, the shell is exactly what it was.
public sealed class FlowRailTests : FlowOSTestContext
{
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(bool railOn, bool menuBoard = false)
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        if (railOn && menuBoard)
            Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.ShellDesktopRail, ReleaseFlags.ShellMenuBoard));
        else if (railOn)
            Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.ShellDesktopRail));

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Student"), new Claim("tenant_id", Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MainLayout>(l => l.Add(c => c.Body, (RenderFragment)(b => b.AddContent(0, "Page body")))));
    }

    [Fact]
    public void RailOn_TheRailHoldsTheWordmarkTheAvatarTheBellAndTheKeys_AndTheShellMarksItself()
    {
        var cut = RenderShell(railOn: true);

        var rail = cut.Find("nav.frl");
        Assert.NotNull(rail.QuerySelector("a.frl-brand"));                      // the wordmark
        Assert.NotNull(rail.QuerySelector("a.fam-trigger"));                    // the avatar, a raised round key at the top of the rail (D52-K2, owner 05.11, boards DeskKeyStyleActual / DeskKeyStyleMenu)
        Assert.NotNull(rail.QuerySelector("a.frl-key--bell"));                  // the bell
        var keys = rail.QuerySelectorAll(".frl-keys .frl-key").ToList();
        Assert.Equal("/me/feed", keys[0].GetAttribute("href"));                  // Актуальне first
        Assert.Equal("/calendar", keys[1].GetAttribute("href"));                // Календар second
        Assert.Contains("frl-key--menu", keys[^1].ClassList);                   // Меню last, a button, not a page
        Assert.Equal("BUTTON", keys[^1].TagName);
        Assert.Contains("flow-shell--rail", cut.Find(".flow-shell").ClassList);
    }

    // DEC-389 (#9140, boards DeskInbox / DeskEvents): under the wordmark the rail holds the bell «Події» and, beneath it, the envelope «Повідомлення» — two keys, never one.
    [Fact]
    public void RailOn_TheBellOpensTheEvents_AndTheEnvelopeBeneathItOpensTheMessages()
    {
        var cut = RenderShell(railOn: true);

        var keys = cut.Find("nav.frl .frl-top").QuerySelectorAll("a.frl-key--bell").ToList();
        Assert.Equal(["/me/notifications", "/me/messages"], keys.Select(k => k.GetAttribute("href") ?? string.Empty).ToArray());
    }

    [Fact]
    public void RailOff_NoRailIsRendered_AndTheShellKeepsItsHeaderAndDock()
    {
        var cut = RenderShell(railOn: false);

        Assert.Empty(cut.FindAll("nav.frl"));
        Assert.DoesNotContain("flow-shell--rail", cut.Find(".flow-shell").ClassList);
        Assert.NotNull(cut.Find("header.flow-header"));
        Assert.NotNull(cut.Find("nav.dock-wrap"));
    }

    [Fact]
    public void TheMenuKey_RaisesTheLauncher_AndClosesIt()
    {
        var cut = RenderShell(railOn: true);

        cut.Find("button.frl-key--menu").Click();
        Assert.NotEmpty(cut.FindAll("#launcher-sheet"));
        Assert.Equal("true", cut.Find("button.frl-key--menu").GetAttribute("aria-expanded"));

        cut.Find("button.frl-key--menu").Click();
        Assert.Empty(cut.FindAll("#launcher-sheet"));
    }

    // Board DeskMenu (owner 2026-10-22, 2.1): with the board on, the rail's «Меню» stays «Меню» and is the ONLY lit key while its panel is up; the page behind sits under a scrim that closes the panel by a click.
    [Fact]
    public void MenuBoardOn_TheRailMenuKeyStaysMenu_IsTheOnlyLitKey_AndTheScrimClosesThePanel()
    {
        var cut = RenderShell(railOn: true, menuBoard: true);

        cut.Find("button.frl-key--menu").Click();

        var menu = cut.Find("button.frl-key--menu");
        Assert.Equal("Menu", menu.QuerySelector(".frl-lb")!.TextContent.Trim());
        Assert.Contains("is-on", menu.ClassList);
        Assert.DoesNotContain(cut.FindAll(".frl-key.is-on"), k => !k.ClassList.Contains("frl-key--menu"));   // nothing else is lit
        Assert.NotEmpty(cut.FindAll("#launcher-sheet"));

        cut.Find(".ls-scrim--menu").Click();
        Assert.Empty(cut.FindAll("#launcher-sheet"));
    }

    [Fact]
    public void MenuBoardOff_TheRailMenuKeyReadsClose_WhileItsSheetIsUp()
    {
        var cut = RenderShell(railOn: true);

        cut.Find("button.frl-key--menu").Click();

        Assert.Equal("Close", cut.Find("button.frl-key--menu .frl-lb").TextContent.Trim());
    }

    // D52-N12 (#8861): a navigation that ASKS for the panel (`?menu=me`, where a desktop's /me/account lands) raises it even though the rail is already mounted; any other navigation still closes it.
    [Fact]
    public void ANavigationThatAsksForTheMenu_RaisesThePanel_AndAnyOtherClosesIt()
    {
        var cut = RenderShell(railOn: true, menuBoard: true);
        var nav = Services.GetRequiredService<NavigationManager>();

        nav.NavigateTo("/me/feed?menu=me");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#launcher-sheet")));

        nav.NavigateTo("/calendar");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#launcher-sheet")));
    }
    // D52-K4 (owner 05.11, board DeskKeyStyleActual): the rail's key group holds exactly Актуальне, Календар, Меню — Огляд, Учні, Зали, Магазин live in the «Меню» panel only.
    [Fact]
    public void TheKeyGroup_HoldsExactlyActualCalendarAndMenu()
    {
        var cut = RenderShell(railOn: true);

        var keys = cut.Find("nav.frl").QuerySelectorAll(".frl-keys .frl-key").ToList();
        Assert.Equal(["/me/feed", "/calendar", string.Empty], keys.Select(k => k.GetAttribute("href") ?? string.Empty).ToArray());
        Assert.Equal(["Latest", "Calendar", "Menu"], keys.Select(k => k.QuerySelector(".frl-lb")!.TextContent.Trim()).ToArray());
    }

    // D52-K17 (#11679): the rail agrees with the phone dock on which key is current. The bare feed and `group=actual` are «Актуальне»; a feed group of its own, and a place of the teacher or
    // the studio, are «Меню» — and exactly one key reads as the current page.
    [Theory]
    [InlineData("/me/feed", "Latest")]
    [InlineData("/me/feed?group=actual", "Latest")]
    [InlineData("/me/feed?group=bookings&view=interest", "Menu")]
    [InlineData("/me/feed?group=students", "Menu")]
    [InlineData("/practitioner/profile", "Menu")]
    [InlineData("/calendar", "Calendar")]
    public void TheCurrentKey_FollowsTheSameRuleAsThePhoneDock(string address, string current)
    {
        var cut = RenderShell(railOn: true);
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);

        cut.WaitForAssertion(() =>
        {
            var keys = cut.Find("nav.frl").QuerySelectorAll(".frl-keys .frl-key").ToList();
            var named = keys.Where(k => k.GetAttribute("aria-current") == "page").Select(k => k.QuerySelector(".frl-lb")!.TextContent.Trim()).ToArray();
            Assert.Equal([current], named);
            Assert.Equal([current], keys.Where(k => k.ClassList.Contains("is-on")).Select(k => k.QuerySelector(".frl-lb")!.TextContent.Trim()).ToArray());
        });
    }
}
