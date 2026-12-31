using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #6368 — the dock's «Меню» key raises the launcher sheet over the current page without navigating
// (FlowDock spec → Modes; docs/ui/pages/workspace/spec.md → The launcher sheet). It is lit only while
// the sheet is up, reading «Закрити» with ✕ (the sheet's only ✕, #6392), and only one key is lit at a time.
public sealed class FlowDockMenuTests : FlowOSTestContext
{
    [Fact]
    public void AtRest_MenuIsUnlit_ReadsMenu_AndNoSheetIsOpen()
    {
        var cut = Render<FlowDock>();

        var menu = cut.Find(".dk-key--menu");
        Assert.DoesNotContain("is-on", menu.GetAttribute("class") ?? string.Empty);
        Assert.Equal("false", menu.GetAttribute("aria-expanded"));
        Assert.Equal(LauncherSheet.SheetId, menu.GetAttribute("aria-controls"));
        Assert.Contains(Text("Nav.Menu"), menu.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    [Fact]
    public void Pressing_Menu_RaisesTheSheet_WithoutNavigating_AndLightsOnlyTheMenuKey()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("calendar");
        var cut = Render<FlowDock>();
        Assert.Contains("is-on", CalendarKey(cut).GetAttribute("class") ?? string.Empty);

        cut.Find(".dk-key--menu").Click();

        Assert.EndsWith("/calendar", nav.Uri);
        var sheet = cut.Find(".ls-sheet");
        Assert.Equal(LauncherSheet.SheetId, sheet.Id);
        Assert.Equal("dialog", sheet.GetAttribute("role"));
        var menu = cut.Find(".dk-key--menu");
        Assert.Contains("is-on", menu.GetAttribute("class") ?? string.Empty);
        Assert.Equal("true", menu.GetAttribute("aria-expanded"));
        // Board DockFour: the key keeps «Меню» while its sheet is open; the board draws no «Закрити».
        Assert.Contains(Text("Nav.Menu"), menu.TextContent, StringComparison.Ordinal);
        // Only one key is lit: the page key under the sheet goes quiet, but still says where you are.
        Assert.DoesNotContain("is-on", CalendarKey(cut).GetAttribute("class") ?? string.Empty);
        Assert.Equal("page", CalendarKey(cut).GetAttribute("aria-current"));
    }

    // #13900 — the system «back» of the app closes the menu, and the host hears of both.
    [Fact]
    public async Task StepBack_ClosesTheMenu_AndTheHostHearsIt()
    {
        List<bool> told = [];
        var cut = Render<FlowDock>(p => p.Add(d => d.OnColumn, open => told.Add(open)));
        cut.Find(".dk-key--menu").Click();
        Assert.Equal([true], told);

        await cut.InvokeAsync(cut.Instance.StepBack);

        Assert.Equal([true, false], told);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ls-sheet")));
    }

    // #13905 — «back» leaves an opened tile first; a link the host follows leaves the whole menu.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task WithATileOpen_ALinkOfTheHostClosesTheMenu_AndBackOnlyTheTile(bool back, bool menuStays)
    {
        SignedIn();
        var tile = new FlowOS.Web.Feed.MenuTile("money", "Гроші", "", "wallet", [new("Оплати", "/admin/payments"), new("Рахунки", "/admin/invoices")]);
        var teaching = new FlowOS.Web.Feed.MenuAll([], [], [tile]);
        Services.AddScoped<FlowOS.Web.Feed.IMenuReader>(_ => new CountingMenu { Menu = FlowOS.Web.Feed.PersonMenu.Empty with { Teaching = teaching, Teaches = true } });
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();
        cut.WaitForElement("button[data-tile='money']").Click();
        cut.WaitForElement(".dp-back");

        await cut.InvokeAsync(back ? cut.Instance.StepBack : cut.Instance.CloseColumn);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".dp-back")));
        cut.WaitForAssertion(() => Assert.Equal(menuStays, cut.FindAll(".ls-sheet").Count == 1));
    }

    // #13900 — a host that signs out by its own means brings the person's part itself; the sheet then draws no form to /account/logout.
    [Fact]
    public void MenuPerson_StandsInThePlaceOfTheSheetsOwnCard()
    {
        var cut = Render<FlowDock>(p => p.Add(d => d.MenuPerson, "<b class=\"own-card\">Марія</b>"));

        cut.Find(".dk-key--menu").Click();

        Assert.Equal("Марія", cut.Find(".dp-me .own-card").TextContent);
        Assert.Empty(cut.FindAll("form"));
    }

    // #13900 — the app takes the dock away under a sheet and puts it back; the menu it has already read is not read again for that.
    [Fact]
    public void ADockThatComesBack_DoesNotReadTheMenuAgain()
    {
        SignedIn();
        var reader = new CountingMenu();
        Services.AddScoped<FlowOS.Web.Feed.IMenuReader>(_ => reader);

        Render<FlowDock>().WaitForAssertion(() => Assert.Equal(1, reader.Reads));
        var back = Render<FlowDock>();
        Assert.Equal(1, reader.Reads);

        back.Find(".dk-key--menu").Click();
        back.WaitForAssertion(() => Assert.Equal(2, reader.Reads));
    }

    // #13900 — the host is asked first about a failed read: a spent session is its own to end, and the sheet then says nothing.
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void AFailedRead_IsTheHostsFirst(bool taken, int errors)
    {
        SignedIn();
        Services.AddScoped<FlowOS.Web.Feed.IMenuReader>(_ => new CountingMenu { Fails = true });
        List<Exception> asked = [];
        ScreenFailure host = e => { asked.Add(e); return taken; };

        var cut = Render<CascadingValue<ScreenFailure>>(p => p.Add(c => c.Value, host).AddChildContent<LauncherSheet>());

        cut.WaitForAssertion(() => Assert.NotEmpty(asked));
        Assert.Equal(errors, cut.FindComponents<FlowErrorState>().Count);
    }

    private void SignedIn() => Services.AddCascadingValue(_ => Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(
        new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity("test")))));

    private sealed class CountingMenu : FlowOS.Web.Feed.IMenuReader
    {
        public int Reads { get; private set; }

        public bool Fails { get; init; }

        public FlowOS.Web.Feed.PersonMenu Menu { get; init; } = FlowOS.Web.Feed.PersonMenu.Empty;

        public Task<FlowOS.Web.Feed.PersonMenu> ReadAsync(System.Security.Claims.ClaimsPrincipal user, CancellationToken cancellationToken)
        {
            Reads++;
            return Fails ? Task.FromException<FlowOS.Web.Feed.PersonMenu>(new HttpRequestException("offline")) : Task.FromResult(Menu);
        }
    }

    // D52-K17 (owner 2026-11-12, #8305): «Меню» names where the person is on a page a launcher tile opened; «Актуальне» and «Календар» keep theirs.
    [Theory]
    [InlineData("practitioner/find-hall", true)]
    [InlineData("practitioner/collaborations", true)]
    [InlineData("admin/schedule/new", true)]
    [InlineData("me/feed?group=orders", true)]
    [InlineData("me/feed?group=orders&view=all", true)]
    [InlineData("me/feed", false)]
    [InlineData("me/feed?group=actual", false)]
    [InlineData("me/feed?view=all", false)]
    [InlineData("calendar", false)]
    [InlineData("me/messages", false)]
    [InlineData("practitionerx/find-hall", false)]
    public void MenuIsLit_OnAPageALauncherTileOpens_AndOnlyThere(string path, bool lit)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);

        var cut = Render<FlowDock>();

        var menu = cut.Find(".dk-key--menu");
        Assert.Equal(lit, (menu.GetAttribute("class") ?? string.Empty).Contains("is-on", StringComparison.Ordinal));
        Assert.Equal(lit ? "page" : null, menu.GetAttribute("aria-current"));
        Assert.Equal("false", menu.GetAttribute("aria-expanded"));
        Assert.Contains(Text("Nav.Menu"), menu.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void OnALauncherPage_OnlyMenuIsLit_AndTheSheetIsNotUp()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("practitioner/find-hall");

        var cut = Render<FlowDock>();

        Assert.DoesNotContain("is-on", CalendarKey(cut).GetAttribute("class") ?? string.Empty);
        Assert.DoesNotContain("is-on", cut.FindAll(".dk-key").First(k => k.GetAttribute("href") == "/me/feed").GetAttribute("class") ?? string.Empty);
        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    // #8851 — a tap on «Актуальне» while the bare feed is already open has nothing to navigate to: it scrolls to the top (D52-R14).
    [Fact]
    public void Pressing_Actual_OnTheOpenFeed_ScrollsToTheTop()
    {
        var module = JSInterop.SetupModule($"./js/feed-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("scrollToTop");
        Services.GetRequiredService<NavigationManager>().NavigateTo("me/feed");
        var cut = Render<FlowDock>();

        cut.Find("a.dk-key[href='/me/feed']").Click();

        cut.WaitForAssertion(() => module.VerifyInvoke("scrollToTop"));
    }

    [Fact]
    public void WhileAFlowSheetIsUp_MenuIsDisabled_AndCannotStackTheLauncherOverIt()
    {
        var host = Services.GetRequiredService<SheetHostState>();
        var cut = Render<FlowDock>();
        Assert.False(cut.Find(".dk-key--menu").HasAttribute("disabled"));

        host.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "x", null, null, () => Task.CompletedTask, null));
        cut.WaitForAssertion(() => Assert.True(cut.Find(".dk-key--menu").HasAttribute("disabled")));

        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    [Fact]
    public void Pressing_TheLitKey_ClosesTheSheet()
    {
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        cut.Find(".dk-key--menu").Click();

        Assert.Empty(cut.FindAll(".ls-sheet"));
        Assert.Contains(Text("Nav.Menu"), cut.Find(".dk-key--menu").TextContent, StringComparison.Ordinal);
    }

    // #6392 — no ✕ on the sheet: the lit dock key directly below it already reads «Закрити» with ✕.
    // #9448 — the menu leaves with a motion: closed, the sheet stays mounted as «leaving» for the length of --dur-panel and answers nothing, then it is removed. A person who asked for no movement gets no wait.
    // The wait runs on a clock the test owns (#13961): on the real one a loaded host removed the sheet between two reads.
    [Fact]
    public void Closing_TheMenu_KeepsTheSheetMountedAsLeaving_ThenRemovesIt()
    {
        var clock = new ManualTimeProvider();
        Services.AddSingleton<TimeProvider>(clock);
        var module = JSInterop.SetupModule($"./js/motion.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<bool>("prefersReducedMotion").SetResult(false);
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();
        Assert.DoesNotContain("ls-sheet--leaving", cut.Find(".ls-sheet").GetAttribute("class"));

        cut.Find(".dk-key--menu").Click();

        Assert.Contains("ls-sheet--leaving", cut.Find(".ls-sheet").GetAttribute("class"));
        Assert.Contains("ls-scrim--leaving", cut.Find(".ls-scrim").GetAttribute("class"));
        Assert.DoesNotContain("is-on", cut.Find(".dk-key--menu").GetAttribute("class") ?? string.Empty);

        clock.Advance(TimeSpan.FromMilliseconds(219));
        Assert.Single(cut.FindAll(".ls-sheet"));

        clock.Advance(TimeSpan.FromMilliseconds(1));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ls-sheet")), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Closing_TheMenu_WithReducedMotion_RemovesTheSheetAtOnce()
    {
        // The clock never moves: a sheet that waited for it would stay.
        Services.AddSingleton<TimeProvider>(new ManualTimeProvider());
        var module = JSInterop.SetupModule($"./js/motion.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<bool>("prefersReducedMotion").SetResult(true);
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        cut.Find(".dk-key--menu").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ls-sheet")), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void The_Sheet_CarriesNoCloseButtonOfItsOwn()
    {
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        var close = Text("Common.Close");
        Assert.DoesNotContain(cut.Find(".ls-sheet").QuerySelectorAll("button"),
            b => b.TextContent.Contains(close, StringComparison.Ordinal) || b.GetAttribute("aria-label") == close);
    }

    // #6392 — with the ✕ gone, the dialog itself takes focus on open, so no tile is pre-focused.
    [Fact]
    public void On_Open_FocusLandsOnTheSheetItself()
    {
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        var sheet = cut.Find(".ls-sheet");
        Assert.Equal("-1", sheet.GetAttribute("tabindex"));
        cut.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke());
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeElementReferenceTo(sheet);
    }

    [Fact]
    public void A_TapOnTheScrim_ClosesIt()
    {
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        cut.Find(".ls-scrim").Click();

        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    [Fact]
    public void Escape_ClosesIt()
    {
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        cut.Find(".ls-sheet").KeyDown("Escape");

        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    [Fact]
    public async Task A_Swipe_ClosesIt()
    {
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        await cut.InvokeAsync(() => cut.FindComponent<LauncherSheet>().Instance.SwipeClose());

        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    [Fact]
    public void Any_Navigation_ClosesIt()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        cut.InvokeAsync(() => nav.NavigateTo("me/feed"));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ls-sheet")));
    }

    // Owner: «меню из обычного» — a contextual (morphed) dock has no «Меню», and a dock that turns
    // contextual while the sheet is up drops it for good rather than bringing it back afterwards.
    [Fact]
    public void A_ContextualDock_HasNoMenuKey_AndDropsAnOpenSheet_ForGood()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--menu").Click();

        var token = 0;
        cut.InvokeAsync(() => token = dock.Enter(new DockContext(
            OnSave: EventCallback.Empty,
            SaveLabel: "Зберегти",
            OnClose: () => { },
            CloseLabel: "Закрити",
            CloseEnabled: true)));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".dk-key--menu")));
        Assert.Empty(cut.FindAll(".ls-sheet"));

        cut.InvokeAsync(() => dock.Exit(token));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dk-key--menu")));
        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    private static AngleSharp.Dom.IElement CalendarKey(IRenderedComponent<FlowDock> cut) =>
        cut.FindAll("a.dk-key").Single(a => a.GetAttribute("href") == "/calendar");

    private string Text(string key) => Services.GetRequiredService<IStringLocalizer<SharedResource>>()[key];
}
