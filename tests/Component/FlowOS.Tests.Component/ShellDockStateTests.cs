using System;
using System.Threading.Tasks;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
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

    // EnterOver / Replace: a surface that covers another one (the wizard's choice sheet over the wizard) keeps what it covers.
    private ShellDockState NewDock() => new(Services.GetRequiredService<NavigationManager>());

    [Fact]
    public void ExitOfTheCoveringSurface_HandsBackTheCoveredOneWithItsCanSave()
    {
        var dock = NewDock();
        var covered = Ctx();
        var coveredToken = dock.Enter(covered);
        dock.SetCanSave(true);

        var overToken = dock.EnterOver(Ctx());
        Assert.False(dock.CanSave);
        dock.Exit(overToken);

        Assert.Same(covered, dock.Current);
        Assert.True(dock.CanSave);
        dock.Exit(coveredToken);
        Assert.False(dock.ContextActive);
    }

    [Fact]
    public void APlainEnterWhileCovering_DropsTheKeptContext()
    {
        var dock = NewDock();
        dock.Enter(Ctx());
        var overToken = dock.EnterOver(Ctx());

        var sibling = Ctx();
        dock.Enter(sibling);
        dock.Exit(overToken);

        Assert.Same(sibling, dock.Current);
    }

    [Fact]
    public void ReplaceWithAStaleToken_IsANoOp()
    {
        var dock = NewDock();
        var first = Ctx();
        var staleToken = dock.Enter(Ctx());
        dock.Enter(first);

        dock.Replace(staleToken, Ctx());

        Assert.Same(first, dock.Current);
    }

    // A sheet over a sheet over a page (the crop step over the avatar sheet over its page, #10197): each exit hands back the one beneath, innermost first.
    [Fact]
    public void ASecondEnterOver_KeepsEverySurfaceBeneath_AndHandsThemBackOneByOne()
    {
        var dock = NewDock();
        var page = Ctx();
        dock.Enter(page);
        var middle = Ctx();
        var middleToken = dock.EnterOver(middle);
        var topToken = dock.EnterOver(Ctx());

        dock.Exit(topToken);
        Assert.Same(middle, dock.Current);

        dock.Exit(middleToken);
        Assert.Same(page, dock.Current);
    }

    [Fact]
    public void TheMiddleSurfaceExitingFirst_DropsOnlyItself()
    {
        var dock = NewDock();
        var page = Ctx();
        dock.Enter(page);
        var middleToken = dock.EnterOver(Ctx());
        var top = Ctx();
        var topToken = dock.EnterOver(top);

        dock.Exit(middleToken);
        Assert.Same(top, dock.Current);

        dock.Exit(topToken);
        Assert.Same(page, dock.Current);
    }

    // ── the limit of three keys (owner, 2026-10-21; boards EventOwner, EventTeacher, RentRequest, HostingRequest, EditOverview) ──

    private static DockKey Key(string label) => new(label, "check", EventCallback.Empty);

    private static DockContext WithKeys(int count) => new(
        OnSave: EventCallback.Empty, SaveLabel: "Save", OnClose: () => { }, CloseLabel: "Close",
        Keys: [.. Enumerable.Range(1, count).Select(i => Key($"K{i}"))]);

    [Fact]
    public void FourKeysAreWelcome_FiveAreRefused_InDevelopmentAndInTests()
    {
        var dock = NewDock();

        dock.Enter(WithKeys(4));
        Assert.True(dock.ContextActive);

        var ex = Assert.Throws<InvalidOperationException>(() => dock.Enter(WithKeys(5)));
        Assert.Contains("dock.too_many_keys", ex.Message);
        Assert.Contains("K5", ex.Message);                         // it names the keys, so the defect is found by reading the failure
    }

    // The refusal comes BEFORE any state moves: the surface that was on screen keeps its dock, and the token it holds still ends it.
    [Fact]
    public void ARefusedDock_ChangesNothing()
    {
        var dock = NewDock();
        var first = WithKeys(2);
        var token = dock.Enter(first);

        Assert.Throws<InvalidOperationException>(() => dock.Enter(WithKeys(6)));

        Assert.Same(first, dock.Current);
        dock.Exit(token);
        Assert.False(dock.ContextActive);
    }

    [Fact]
    public void TheCloseGuideSaveTriple_NeverExceedsTheLimit()
    {
        var triple = new DockContext(EventCallback.Empty, "Save", () => { }, "Close", OnGuide: () => { }, GuideLabel: "Guide");

        Assert.Equal(3, triple.KeyCount);
        NewDock().Enter(triple);
    }

    // There is NO exemption (owner, 2026-10-21, after an exemption let EventDetail keep five keys): the same six keys are refused whatever a surface says about itself.
    [Fact]
    public void ThereIsNoWayToEnterMoreThanFourKeys_InDevelopmentOrInTests()
    {
        var dock = NewDock();

        Assert.Throws<InvalidOperationException>(() => dock.Enter(WithKeys(6)));
        Assert.Null(dock.Current);
    }

    // The first version was strict only in «Development», and the component tests run in «Test» — so no test ever saw an over-limit dock and the guard stayed green while EventDetail drew five keys.
    [Theory]
    [InlineData("Development")]
    [InlineData("Test")]
    public void InDevelopmentAndInTheTestHost_AnOverLimitDockIsThrown(string environmentName)
    {
        var environment = Substitute.For<Microsoft.Extensions.Hosting.IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        var dock = new ShellDockState(Services.GetRequiredService<NavigationManager>(), null, environment);

        Assert.Throws<InvalidOperationException>(() => dock.Enter(WithKeys(5)));
    }

    // Outside Development a person must not lose a screen to a rule a developer should have met: it is logged and the dock is drawn.
    [Fact]
    public void InProduction_AnOverLimitDockIsLoggedNotThrown()
    {
        var production = Substitute.For<Microsoft.Extensions.Hosting.IHostEnvironment>();
        production.EnvironmentName.Returns("Production");
        var logger = Substitute.For<Microsoft.Extensions.Logging.ILogger<ShellDockState>>();
        var dock = new ShellDockState(Services.GetRequiredService<NavigationManager>(), logger, production);

        dock.Enter(WithKeys(6));

        Assert.True(dock.ContextActive);
        logger.Received().Log(
            Microsoft.Extensions.Logging.LogLevel.Error, Arg.Any<Microsoft.Extensions.Logging.EventId>(), Arg.Any<object>(), null, Arg.Any<Func<object, Exception?, string>>());
    }

    // Replace swaps the keys of the context a token owns; it is the one door that is not Enter, so it holds the same limit (review of #8209) — and, refused, leaves what was on screen.
    [Fact]
    public void Replace_WithFiveKeys_IsRefused_AndTheKeysThatWereThereStay()
    {
        var dock = NewDock();
        var token = dock.Enter(WithKeys(2));
        var before = dock.Current;

        var ex = Assert.Throws<InvalidOperationException>(() => dock.Replace(token, WithKeys(5)));

        Assert.Contains("dock.too_many_keys", ex.Message);
        Assert.Same(before, dock.Current);
        dock.Replace(token, WithKeys(4));                           // four still pass
        Assert.Equal(4, dock.Current!.KeyCount);
    }

    // D52-K1: «Назад» is not a key of the row — the drill-in exit does not count against the four.
    [Fact]
    public void TheDrillInExitKey_IsNotCountedAgainstTheLimit()
    {
        var dock = NewDock();
        var context = WithKeys(4) with { Keys = [.. WithKeys(4).Keys!, Key("Back") with { Role = DockRoles.Exit }] };

        Assert.Equal(4, context.KeyCount);
        dock.Enter(context);
        Assert.True(dock.ContextActive);
    }
}
