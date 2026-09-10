using System;
using System.Threading.Tasks;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2822 — the contextual Save/Close dock rendered on a fresh load of /practitioner/profile/edit but
// vanished when the page was reached by an in-app click: MainLayout.OnLocationChanged fired a blanket
// Dock.Exit() that raced the destination editor's OnInitialized Dock.Enter() and landed last, leaving
// the nav-dock (Feed·Calendar·Profile) and no way to save the bio. ExitIfForeign compares the dock's
// origin route to the current one so the outcome no longer depends on that ordering: a dock the current
// route set for itself survives, a dock left behind by a route we navigated away from is cleared (#2654).
public sealed class ShellDockStateTests : FlowOSTestContext
{
    private static DockContext Ctx() => new(
        OnSave: Microsoft.AspNetCore.Components.EventCallback.Empty,
        SaveLabel: "Save",
        OnClose: () => { },
        CloseLabel: "Close");

    [Fact]
    public void ExitIfForeign_KeepsADockTheCurrentRouteSetForItself()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/profile/edit");
        var dock = new ShellDockState(nav);

        dock.Enter(Ctx());
        // MainLayout's navigation handler runs after the editor already Entered — the #2822 race.
        dock.ExitIfForeign();

        Assert.True(dock.ContextActive);
    }

    [Fact]
    public void ExitIfForeign_KeepsTheDockWhenOnlyTheQueryStringDiffers()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/profile/edit?active=about");
        var dock = new ShellDockState(nav);
        dock.Enter(Ctx());

        // Same editor, different category tab — the dock belongs to the surface, not the ?active value.
        nav.NavigateTo("practitioner/profile/edit?active=gallery");
        dock.ExitIfForeign();

        Assert.True(dock.ContextActive);
    }

    [Fact]
    public void ExitIfForeign_ClearsADockLeftBehindByAPreviousRoute()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("me/feed");
        var dock = new ShellDockState(nav);
        dock.Enter(Ctx());

        // A sheet on the feed left its dock and did not Exit on dispose (#2654); leaving the surface
        // must still drop it.
        nav.NavigateTo("me/settings");
        dock.ExitIfForeign();

        Assert.False(dock.ContextActive);
    }

    [Fact]
    public void ExitIfForeign_IsANoOpWhenNoDockIsActive()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("me/feed");
        var dock = new ShellDockState(nav);

        dock.ExitIfForeign();

        Assert.False(dock.ContextActive);
    }

    // #5563 — two category bodies sharing one @switch on the same page (EditProfilePage's
    // Основне/Соцмережі/Галерея) are siblings, not a navigation: Blazor builds the NEW body's
    // OnInitialized (Enter) BEFORE it disposes the OLD one (Exit). A parameterless Exit() had no way to
    // tell "my own context" from "the context a sibling just entered a moment ago" and cleared it
    // regardless — reproduced live: Основне → Соцмережі lost Закрити/Зберегти and no later tab switch
    // brought it back, because each subsequent Enter was itself clobbered by the THEN-disposing sibling.
    [Fact]
    public void Exit_WithAStaleToken_DoesNotClearAContextASiblingHasSinceEntered()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/profile/edit?active=social");
        var dock = new ShellDockState(nav);

        var oldToken = dock.Enter(Ctx());
        // The new tab's body initializes (Enter) BEFORE the old tab's body disposes (Exit) — the
        // ordering #5563 was found under.
        dock.Enter(Ctx());
        dock.Exit(oldToken);

        Assert.True(dock.ContextActive);
    }

    [Fact]
    public void Exit_WithTheCurrentToken_ClearsTheDock()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/profile/edit?active=social");
        var dock = new ShellDockState(nav);

        var token = dock.Enter(Ctx());
        dock.Exit(token);

        Assert.False(dock.ContextActive);
    }
}
