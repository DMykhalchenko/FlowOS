using System.Reflection;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// TRC-FEED-PROJECTION-001 / #1896 / #2004 — a feed card's open action drills into the item's detail.
public sealed class FeedPageTests : FlowOSTestContext
{
    // #2283 — every rendered feed lands its scroll on «зараз» through this module, so it must be set
    // up for the whole class, not just the centring tests.
    private readonly BunitJSModuleInterop _feedFocus;

    public FeedPageTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    // #2004 — opening a feed item drills in via FlowMasterDetail (EventDetail in the detail slot), NOT
    // a full-page nav to /me/event/{id}. The detail focuses the person (teacher name), class as sub.
    [Fact]
    public void OpenItem_OpensEventDetailInPlace_WithoutNavigating()
    {
        var slotId = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new SingleItemFeedStore(slotId));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Scheduling.IEventDetailClient>(_ => new FakeEventDetailClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => new NullAttendanceAdminClient());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.cr")));
        cut.Find("button.cr").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        // Drills in place: the master-detail marks detail-open and EventDetail renders (.ev-shell); no nav.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fmd.fmd-detail-open")));
        Assert.NotEmpty(cut.FindAll(".ev-shell"));
        Assert.DoesNotContain($"/me/event/{slotId}", nav.Uri);
        // The student sheet names the teacher (board EventStudent).
        Assert.Contains("Olena Focus", cut.Find("[data-testid=esv-teacher]").TextContent);
    }

    // #11704 — the link «Прийняти оплату» of «Події» follows: `?pay=` opens the named class at the pay step of that booking.
    [Fact]
    public void TheClassLinkWithABookingToPay_OpensTheClassAtThatStep()
    {
        var slotId = Guid.NewGuid();
        var booking = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new SingleItemFeedStore(slotId));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Scheduling.IEventDetailClient>(_ => new FakeEventDetailClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => new NullAttendanceAdminClient());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?event={slotId}&pay={booking}");

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() =>
        {
            var detail = cut.FindComponent<EventDetail>().Instance;
            Assert.Equal(slotId, detail.SlotId);
            Assert.Equal(EventDetailIntent.AcceptPayment, detail.Intent);
            Assert.Equal(booking, detail.IntentBookingId);
        });
    }

    // #7320 (boards TabletSplit / DeskActual) — the row whose detail is open is marked aria-current on its wrapper, so the
    // list can tint it beside the panel; a row that is not open carries no mark, and closing the detail clears it.
    [Fact]
    public void OpenRow_IsMarkedAriaCurrent_AndTheMarkClearsWhenTheDetailCloses()
    {
        var slotId = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new SingleItemFeedStore(slotId));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Scheduling.IEventDetailClient>(_ => new FakeEventDetailClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => new NullAttendanceAdminClient());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.cr")));
        Assert.Empty(cut.FindAll(".fd-item[aria-current]"));

        cut.Find("button.cr").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item[aria-current='true']")));
        Assert.Single(cut.FindAll(".fd-item"));

        cut.Find(".fmd-detail").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-item[aria-current]")));
    }

    // #6198 — switching feed groups while EventDetail is open left its dock keys («Редагувати»,
    // «Додати запис») showing on the group switched TO, because ExitIfForeign compares only the
    // ROUTE (CurrentPath()) and a group switch never changes it — /me/feed stays /me/feed. EventDetail's
    // own Dispose is supposed to Dock.Exit(), but the owning page now backstops it explicitly
    // (FeedPage.ClearSelection → ShellDockState.ExitOwnedFamily) since a per-sheet Dispose is not the
    // only way this page's detail pane can close. Repro: open the item (dock now shows EventDetail's
    // keys), switch to the ring's next group WITHOUT touching «Назад» first, assert nothing survives.
    [Fact]
    public void SwitchingFeedGroup_WhileEventDetailOpen_ClearsItsDockKeys()
    {
        var slotId = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new SlotAndEmptyGroupFeedStore(slotId));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Scheduling.IEventDetailClient>(_ => new FakeEventDetailClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => new NullAttendanceAdminClient());
        Services.AddScoped(_ => NSubstitute.Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.cr")));
        cut.Find("button.cr").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ev-shell")));
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));

        // The ring's own "next" peek moves the active group — the same gesture a tab tap drives, and the
        // one the live report (#6198) used, without ever tapping EventDetail's own «Назад» first.
        GoTo("test-second");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindComponents<FlowOS.Web.Components.Shared.EventDetail>());
            Assert.Null(dock.Current);
        });
    }

    // #2004 — the pane-vs-sheet decision is the layout law in CSS (FlowMasterDetail Sheet mode), never a
    // C# if(IsMobile) branch: the feed always renders the `.fmd--sheet` master-detail wrapper.
    [Fact]
    public void Feed_ItemOpen_UsesMasterDetailSheetMode_NotAnIsMobileBranch()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MultiItemFeedStore(2));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fmd.fmd--sheet")));
    }

    // #3299 — the ring and the count-gated search span the FULL feed width and sit ABOVE the master-detail
    // split, so opening a detail (which collapses .fmd-master to its 340px basis) narrows ONLY the list
    // items, never the ring or the search. They were INSIDE the master pane and got squeezed with it — the
    // bug. Assert both render but NEITHER lives inside the master-detail (.fmd). The item count no longer
    // decides whether the search is there to check — #3332 retired the count-gate, because a PINNED plate
    // that comes and goes moves the whole feed when you switch cells (see SearchAlwaysPresent below).
    [Fact]
    public void TitleRendersOutsideTheMasterDetailSplit_AndNoPlateIsDrawn()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MultiItemFeedStore(10));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".me-feed-title")));    // the screen's title rendered (the ring is gone from «Актуальне»)
        Assert.Empty(cut.FindAll(".fmd .me-feed-title"));  // ...but NOT inside the master-detail
        Assert.Empty(cut.FindAll(".ftb"));           // #8171 — the plate that used to sit under the title is not drawn at all
    }

    // TRC-FEED-PROJECTION-001 / #1984 — the feed drum must render its items on first load, driven only
    // by the default group auto-selection; it must NOT wait for a ring/tab click. Locks the staging
    // regression "feed appears only after clicking the ring".
    [Fact]
    public void Feed_RendersItemsByDefault_WithoutRingInteraction()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MultiItemFeedStore(3));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        // No .Click() on the ring/group-bar — the drum and its rows must be present from the first render.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));
        Assert.Single(cut.FindAll(".fd"));
    }

    // #8851 — the dock's «Актуальне» key links to the bare /me/feed; with another cell open (?group=favorites) the
    // mounted feed must come back to «Актуальне» rather than keep the cell the old query named.
    [Fact]
    public void BareFeedRoute_WithAnotherGroupOpen_ReturnsToActual()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TwoGroupFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.FavoritesId));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.Contains("Favorites Item", cut.Markup));

        nav.NavigateTo(nav.GetUriWithQueryParameter("group", (string?)null));

        cut.WaitForAssertion(() => Assert.Contains("Actual Item", cut.Markup));
        Assert.DoesNotContain("Favorites Item", cut.Markup);
    }

    // Default active stays «Актуальне» (index 0); the ?group= query pre-activates a specific group.
    [Fact]
    public void Feed_DefaultsToActual_AndGroupQueryPreactivatesAGroup()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TwoGroupFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        // No ?group= → «Актуальне» is active: its item («Actual Item») shows, Favorites' does not.
        var def = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        def.WaitForAssertion(() => Assert.Contains("Actual Item", def.Markup));
        Assert.DoesNotContain("Favorites Item", def.Markup);
        // Read now: since #6172 a MOUNTED feed follows a changed ?group= (the header search navigates to the
        // page it is already on), so after the navigation below `def` shows Discover too — correctly.
        var defaultLabel = def.Find(".me-feed-title").TextContent;

        // ?group=favorites → Favorites is pre-activated instead. A SupplyParameterFromQuery value is
        // supplied by navigating the NavigationManager, not via .Add (bUnit contract).
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.FavoritesId));
        var disc = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        disc.WaitForAssertion(() => Assert.Contains("Favorites Item", disc.Markup));
        Assert.DoesNotContain("Actual Item", disc.Markup);

        // The ring's active cell must TRACK the active group, not stay pinned to the first tab. This
        // fails if FeedPage binds ActiveId as a literal string (missing @) — the twin of #2001: the two
        // renders would otherwise show the same active label.
        Assert.NotEqual(defaultLabel, disc.Find(".me-feed-title").TextContent);
    }

    // #8449 — the student's «Discover» group is gone; a bookmark of /me/feed?group=discover must land on the
    // default group, not on an error.
    [Fact]
    public void Feed_AnUnknownGroupInTheQuery_LandsOnTheDefaultGroup()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TwoGroupFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", "discover"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Contains("Actual Item", cut.Markup));
        Assert.DoesNotContain("Favorites Item", cut.Markup);
    }

    // #2902 — «Актуальне» is the default active cell resolved BY ID, never by list position. The ring is
    // now laid out centre-anchored, so «Актуальне» sits MID-list (a low-frequency cell is _groups[0]); a
    // default of _groups[0] would open the ring on that edge cell. This store returns «Актуальне» at a
    // non-zero index to prove the page finds it by id.
    [Fact]
    public void Feed_DefaultActive_IsActual_EvenWhenNotFirstInTheRing()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ActualNotFirstFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        // Active on init is «Актуальне» (its item shows), not the edge cell at index 0.
        cut.WaitForAssertion(() => Assert.Contains("Actual Item", cut.Markup));
        Assert.DoesNotContain("Edge Item", cut.Markup);
    }

    // TRC-FEED-PROJECTION-001 / #2283 — the drum's «зараз» focus is positional (whichever row centres),
    // so the row nearest now must be marked for feed-focus.js to land the initial scroll on it. Exactly
    // one row carries the marker, and it is the one closest to now on EITHER side — the boundary between
    // the future half above and the past week below (component-canon §6a).
    [Fact]
    public void Feed_MarksTheRowNearestNow_AsTheDrumFocus()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".fd-item").Count));
        var marked = cut.FindAll(".fd-item[data-fd-now]");
        Assert.Single(marked);
        Assert.Contains(TimeAxisFeedStore.NowTitle, marked[0].TextContent);

        // Ascending, nearest first (#6833): the marked row sits after the past row and before the far future.
        var rows = cut.FindAll(".fd-item");
        Assert.Equal(2, rows.ToList().FindIndex(r => r.HasAttribute("data-fd-now")));
    }

    // #2283 — on load the drum centres «зараз» through a scoped JS module (the scroll container is
    // main.flow-content, not the document, so this cannot be done in CSS). No inline style, no smooth
    // scroll: the centred focus is the drum's REST state, so prefers-reduced-motion is satisfied
    // unconditionally — the module is never handed a behaviour flag.
    [Fact]
    public void Feed_CentresNowRowOnLoad_ViaScopedModule_WithNoSmoothScroll()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(_feedFocus.Invocations["centreNow"]));
        // The drum element is the only argument — no scroll-behaviour flag exists to pass.
        Assert.Single(_feedFocus.Invocations["centreNow"].Single().Arguments);
    }

    // #6172 — the period scope lives only on a cell with a «зараз» axis (HasTimelineAxis); elsewhere the filter does not offer «Період».
    // #6198 — Discover and Favorites now DO carry the picker (see PeriodScope_IsOffered_OnFavorites/
    // Discover below), so this test moved off Favorites onto NewStudents — still genuinely axis-less
    // (relationship order, no per-row occurrence to narrow by at all, unlike Discover/Favorites' rows).
    [Fact]
    public void PeriodScope_IsAbsent_OnACellWithNoTimelineAxis()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TwoNewStudentsFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff")));
        Assert.False(cut.Offers("period"));
    }

    [Fact]
    public void PeriodScope_IsOffered_OnATimelineAxisCell()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.True(cut.Offers("period")));
    }

    // #6190 — the confirmed live repro: `slots` («Заняття») is a date-grouped chronological list (it
    // gets day-divider headers, `FeedDayMarkerRule.Timeless` does not name it) and must carry the period
    // scope like «Актуальне», not the empty plate the old 3-role allowlist gave it.
    [Fact]
    public void PeriodScope_IsOffered_OnANonStudentChronologicalCell()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new SlotsFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.True(cut.Offers("period")));
    }

    // #6198 (owner ruling) / DEC-108 — «Обране»'s followed PEOPLE never leave, period or not (#2820: a
    // followed person always renders, even class-less); only the followed studios' slot cards are
    // narrowed by the picker.
    // #11967 (board FavoritesEmpty, D52-X55): «Обране» with nobody followed is not «your feed is empty» — it is one quiet row and a hint that names «Дії»,
    // with no group headers. Following someone who is quiet keeps the old phrase path (#2781), so the state is keyed on WHO is followed, not on the rows.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Favorites_AtZero_SaysNobodyIsFollowed_OnlyWhenNobodyIs(bool followsAnyone, bool expectsStateZero)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyFavoritesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient(followsAnyone));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(expectsStateZero ? "[data-testid=favorites-empty]" : ".fd-empty")));
        Assert.Empty(cut.FindAll(".fd-fav-head"));
        if (expectsStateZero)
        {
            Assert.Equal("Nothing in your favorites yet", cut.Find(".fd-fav-empty-line").TextContent);
            Assert.Contains("«Actions» below", cut.Find(".fd-fav-empty-hint--narrow").TextContent, StringComparison.Ordinal);
            Assert.Contains("«Find a class» at the top", cut.Find(".fd-fav-empty-hint--wide").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("Nothing in your feed yet.", cut.Markup, StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(cut.FindAll("[data-testid=favorites-empty]"));
        }
    }

    // #14157 (board FavoritesEmpty, D52-X55c): with D52-K22 on there is no «Дії» in the dock, so the key is «Знайти» and the hint names it — in the same words as the key.
    [Theory]
    [InlineData(true, false, "«Find» below")]
    [InlineData(false, false, "«Actions» below")]
    [InlineData(true, true, null)]
    public void Favorites_AtZero_NamesTheKeyThatStandsInTheDock(bool primaryInDock, bool followsAnyone, string? hint)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(primaryInDock
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellDockPrimaryAction)
            : new OffReleaseFlagGate());
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyFavoritesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new FlowOS.Web.Feed.RoleBasedFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient(followsAnyone));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(hint is null ? ".fd-empty:not([aria-busy])" : "[data-testid=favorites-empty]")));
        if (hint is not null)
            Assert.Contains(hint, cut.Find(".fd-fav-empty-hint--narrow").TextContent, StringComparison.Ordinal);

        // What the dock was handed, not what the page would hand it: the answer about the follows comes after the first registration.
        cut.WaitForAssertion(() =>
        {
            var primary = Services.GetRequiredService<FlowOS.Web.Components.ShellActionsState>().Current?.Actions.FirstOrDefault(a => a.IsPrimary);
            if (hint is null)
                Assert.Null(primary);
            else
                Assert.Equal(("Find", "compass", false), (primary!.CompactText, primary.CompactGlyph, primary.Create));
        });
    }

    // Review of #11973: while «does this person follow anyone?» is still in flight, «Обране» must not claim nobody is followed — the answer may be yes.
    [Fact]
    public async Task Favorites_AtZero_SaysNothing_WhileTheFollowAnswerIsPending_AndNotNobody_WhenItIsYes()
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyFavoritesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient(pending: answer.Task));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty[aria-busy=true]")));
        Assert.Empty(cut.FindAll("[data-testid=favorites-empty]"));
        Assert.DoesNotContain("Nothing in your feed yet.", cut.Markup, StringComparison.Ordinal);

        answer.SetResult(true);
        await cut.InvokeAsync(() => { });

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-empty[aria-busy=true]")));
        Assert.Empty(cut.FindAll("[data-testid=favorites-empty]"));
    }

    [Fact]
    public async Task PeriodScope_IsOffered_OnFavorites_ButNeverHidesTheFollowedPeople()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new FavoritesPeriodFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // Wait for the ROWS, not the picker — see PeriodScope_IsOffered_OnDiscover_... (#7261).
        cut.WaitForAssertion(() =>
        {
            Assert.True(cut.Offers("period"));
            Assert.Contains("Followed Person", cut.Markup);
            Assert.Contains("Distant Studio Class", cut.Markup);
        });

        // #6355 (CI flake) — see PeriodScope_IsOffered_OnDiscover_...'s identical comment above.
        await cut.PickAsync("period", 1); // «Тиждень»

        cut.WaitForAssertion(() => Assert.DoesNotContain("Distant Studio Class", cut.Markup));
        Assert.Contains("Followed Person", cut.Markup);
    }

    // #6172 — «Тиждень» looks FORWARD from «зараз»: every row at/behind it leaves (the old ShowPast=false
    // half), rows past a week ahead leave too. The choice is persisted by name.
    // #6198 (owner ruling) — FeedNowMarker is now retired on this cell UNCONDITIONALLY, the moment it
    // carries the picker — not only once the period is narrowed (before #6198 the marker and the
    // picker's default «Усе» rendered together, which is exactly the redundancy #6198 was filed about).
    [Fact]
    public async Task ChoosingWeek_RemovesPastRows_AndTheNowMarkerIsAlreadyRetired()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        feedPrefs.Setup<Dictionary<string, string>>("getPeriods").SetResult([]);
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".fd-item").Count));
        Assert.Empty(cut.FindAll(".fd-now"));

        // #6355 (CI flake) — see PeriodScope_IsOffered_OnDiscover_...'s identical comment above.
        await cut.PickAsync("period", 1);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));
        Assert.DoesNotContain("Recent Past", cut.Markup);
        Assert.DoesNotContain("Week Ago", cut.Markup);
        Assert.Contains(TimeAxisFeedStore.NowTitle, cut.Markup);
        Assert.Contains("Far Future", cut.Markup);
        Assert.Empty(cut.FindAll(".fd-now"));
        // #6382 C — a plain timeline cell's plate already shows the active segment, so no line names it.
        Assert.Empty(cut.FindAll(".fd-period-line"));
        var setCalls = feedPrefs.Invocations["setPeriod"];
        Assert.Single(setCalls);
        Assert.Equal(FeedGroupPolicy.ActualId, setCalls[0].Arguments[0]);
        Assert.Equal("Week", setCalls[0].Arguments[1]);
    }

    // A persisted period is applied on arrival — the choice survives visits, as ShowPast's did (#6140).
    [Fact]
    public async Task PersistedPeriod_IsAppliedOnArrival()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        feedPrefs.Setup<Dictionary<string, string>>("getPeriods").SetResult(new() { [FeedGroupPolicy.ActualId] = "Week" });
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));
        Assert.Equal(1, cut.ActiveIndex("period"));
    }

    // #6840 (owner ruling 2026-10-02, option A) — the period is kept PER CELL: a «Тиждень» chosen on another
    // cell is not this cell's choice, so this cell opens at «Усе» and no line names a narrowing here.
    [Fact]
    public async Task PeriodPersistedForAnotherCell_DoesNotNarrowThisOne()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        feedPrefs.Setup<Dictionary<string, string>>("getPeriods").SetResult(new() { [FeedGroupPolicy.BookingsId] = "Week" });
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".fd-item").Count));
        Assert.Equal(2, cut.ActiveIndex("period"));
        Assert.Empty(cut.FindAll(".fd-period-line"));
    }

    // #6600 — the persisted period is read over JS interop, so it arrives AFTER the first data render. Rows
    // painted under the default «Усе» in that gap, then re-filtered to the user's choice: a visible flash on
    // every arrival. While the read is outstanding the cell must not paint any rows.
    [Fact]
    public async Task WhileThePersistedPeriodIsUnread_NoRowsArePainted()
    {
        var store = new TimeAxisFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        var getPeriod = feedPrefs.Setup<Dictionary<string, string>>("getPeriods");
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // The store answers at once, so the rows are LOADED and would be visible if nothing held them. "Loaded" is an event the store can report: wait for the page to have asked for the rows
        // (a poll with a ceiling, not a fixed window), then let the dispatcher finish what it queued behind that load, and only then look (#8754).
        Assert.True(SpinWait.SpinUntil(() => store.Loads > 0, TimeSpan.FromSeconds(10)));
        await cut.InvokeAsync(() => { });
        Assert.Empty(cut.FindAll(".fd-item"));

        getPeriod.SetResult(new() { [FeedGroupPolicy.ActualId] = "Week" });

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));
        Assert.Equal(1, cut.ActiveIndex("period"));
    }

    // #6172 (review) — the search counted over the cell's WHOLE window, so the row it promised must not be
    // hidden again by a period chosen for browsing: under a text filter the period is not applied, and its
    // control stays in the filter muted, with its reason, for as long as the filter stands (board FeedFanSearching).
    [Fact]
    public void AFilterFromTheHeaderSearch_ReadsTheWholeWindow_EvenUnderANarrowedPeriod()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        feedPrefs.Setup<Dictionary<string, string>>("getPeriods").SetResult(new() { [FeedGroupPolicy.ActualId] = "Week" });
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("q", "Recent Past"));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));
        Assert.Contains("Recent Past", cut.Markup);
        Assert.NotEmpty(cut.FindAll(".ff"));

        // FeedFanSearching (#8171, layer 2): the period stays in the filter, muted with its reason in words, and it is not an action. The positive halves
        // are in the same test: the pill is found, it is disabled, and it names the reason — so "muted" is not passing because the pill is simply absent.
        Assert.True(cut.Offers("period"));
        var pill = cut.Find(".ff-row .ff-pill[data-category='period']");
        Assert.True(pill.HasAttribute("disabled"));
        Assert.NotEmpty(pill.QuerySelectorAll(".ff-pill-v"));
        Assert.Empty(cut.FindAll(".ff-row .ff-pill.ff-lit[data-category='period']"));
    }

    // FeedSearchAll (#8171, layer 3): «Шукати в усіх стрічках →» in the «Пошук» card opens the result sheet — the rows that match across the ring, grouped by cell with a count — and a hit leads into
    // its cell already filtered. The positive halves are in the same test: the link is found, the sheet appears only after the click, and it names the cell and the row.
    [Fact]
    public void SearchAll_OpensTheResultSheet_AndAGroupLeadsIntoItsCellFiltered()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TimeAxisFeedStore());
        Services.AddScoped<CrossFeedSearch>();
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var feedPrefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        feedPrefs.Setup<Dictionary<string, string>>("getPeriods").SetResult(new());
        feedPrefs.SetupVoid("setPeriod", _ => true).SetVoidResult();
        // The sheet panel imports its swipe and focus modules (declared once in the context WITHOUT a result, which hangs the first real attach).
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
        {
            var sheet = JSInterop.SetupModule($"./js/{module}.js?v={AssetVersion.Current}");
            sheet.SetupVoid("attach", _ => true).SetVoidResult();
            sheet.SetupVoid("detach", _ => true).SetVoidResult();
        }
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("q", "Recent Past"));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));
        Assert.Empty(cut.FindAll(".cfr-grp"));

        cut.Find(".ff-row .ff-pill[data-category='q']").Click();
        // The card link is drawn by the render the pill's click starts; finding it at once raced that render (red on PR #11484's run 45650123640, green elsewhere).
        cut.WaitForElement("button.ff-card-link").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cfr-grp")));
        Assert.Empty(cut.FindAll(".ff-pop"));
        Assert.Contains("Recent Past", cut.Find(".cfr-hit .cfr-t").TextContent);

        cut.Find(".cfr-grp").Click();

        var target = new Uri(nav.Uri);
        Assert.Equal("/me/feed", target.AbsolutePath);
        Assert.Contains($"group={FeedGroupPolicy.ActualId}", target.Query);
        Assert.Contains("q=Recent%20Past", target.Query);
    }

    // #6172 — period-filtered-empty: a cell with ONLY past rows under a narrowed period must not read as
    // true-empty (page-canon §6a, #2500/#2724). Distinct message + an inline action that restores «Усе»,
    // reusing that segment's own label.
    [Fact]
    public async Task PeriodFilteredEmpty_ShowsDistinctMessage_WithAnActionThatRestoresAll()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ActualWithPastFeedStore(FeedRole.Student));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Contains("Finished Class", cut.Markup));

        // #6355 (CI flake) — see PeriodScope_IsOffered_OnDiscover_...'s identical comment above.
        await cut.PickAsync("period", 1);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-item")));
        // Distinct from the true-empty assist barrel AND from the search-no-results message.
        Assert.Equal("Nothing in this period.", cut.Find(".fd-empty-msg").TextContent.Trim());
        var action = cut.Find(".fd-empty-action");
        Assert.Equal("All", action.TextContent.Trim());

        action.Click();

        cut.WaitForAssertion(() => Assert.Contains("Finished Class", cut.Markup));
    }

    // #2283 — switching the ring cell replaces the feed's content, so the drum re-centres on the new
    // feed's «зараз». A search keystroke or an in-place booking refresh must NOT re-centre (it would
    // yank the master out from under an open detail sheet) — covered by the single invocation above.
    [Fact]
    public void Feed_ReCentresOnGroupSwitch()
    {
        // Two TIME-AXIS cells on purpose (#2519): a relationship feed of people has no «зараз» to centre
        // on — a person is not an event in time — so switching INTO one correctly centres nothing. Both
        // Discover and, since #2820, Обране (person-first) are such feeds, so neither is a valid
        // re-centre target; this store's second cell is a plain student time-axis cell instead.
        // Re-centring is a property of the time axis, and the test must exercise it on cells that have
        // one, or it asserts a behaviour the canon does not claim.
        Services.AddScoped<IActiveFeedStore>(_ => new TwoTimeAxisFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(_feedFocus.Invocations["centreNow"]));

        GoTo(FeedGroupPolicy.FavoritesId);

        cut.WaitForAssertion(() => Assert.Contains("Favorites Item", cut.Markup));
        cut.WaitForAssertion(() => Assert.Equal(2, _feedFocus.Invocations["centreNow"].Count));
    }

    // #2820 — Обране is PERSON-FIRST. A followed PERSON with no upcoming class must still render (as a
    // person card carrying «Поки без занять»), NOT be dropped: the old lens showed only a followed
    // actor's upcoming slots, so following a teacher with an empty schedule produced an empty cell and
    // the follow read as broken. The mixed cell renders that class-less person AND a followed studio's
    // class slot side by side — the regression that #2820 fixes.
    [Fact]
    public void FavoritesGroup_RendersClasslessFollowedPerson_AlongsideStudioClass()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MixedFavoritesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() =>
        {
            // the class-less followed PERSON is present, not dropped — the #2820 fix
            Assert.Contains("Followed Person", cut.Markup);
            Assert.Contains("Hatha · Київ", cut.Markup);
            Assert.Contains("no classes yet", cut.Markup);
            // and the followed STUDIO is one row in the same cell, opening its page, with its next class on the second line
            Assert.Contains("My Studio", cut.Markup);
            Assert.Contains("href=\"/s/my-studio\"", cut.Markup);
            Assert.Contains("Studio Class", cut.Markup);
            Assert.Equal(2, cut.FindAll(".fav").Count);
        });
    }

    // #6833 (owner ruling 2026-10-02, superseding #1947's week ± window) — Актуальне loads the NEAREST
    // events only: «зараз» to a week ahead, no past half.
    [Fact]
    public void ActualGroup_LoadsInProgressLookbackToWeekAhead_WithNoPastHalf()
    {
        var store = new WindowCapturingFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var beforeLoad = DateTimeOffset.UtcNow;
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotNull(store.CapturedFrom));

        var span = store.CapturedTo!.Value - store.CapturedFrom!.Value;
        Assert.True(store.CapturedFrom!.Value >= beforeLoad.AddHours(-12.1), "window must open at most the in-progress lookback back");
        Assert.InRange(span.TotalDays, 7.4, 7.6); // 12h in-progress lookback + 7 days ahead
    }

    // #2061 (b3) — Актуальне is the «зараз» time-axis: future commitments ABOVE «зараз», the past week
    // BELOW → the «в календар» terminus. Descending FeedTime lays that out top→bottom regardless of the
    // loader's own order. (Forward-only lenses stay ascending — covered by the drum's nearest-first.)
    [Fact]
    public void ActualGroup_OrdersNearestFirst_FarthestLast()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ShuffledActualFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .cr-n").Count));
        var titles = cut.FindAll(".fd .cr-n").Select(e => e.TextContent).ToList();
        Assert.Equal(["Past", "Soon", "Future"], titles); // ascending: nearest first (#6833)
    }

    // #2171 — an empty creator feed suppresses the toolbar, so it must still surface a create affordance.
    // #3304 — that affordance is now ONE row straight to the form, not a menu of three typed options: the
    // event type is chosen inside the form, where it can still be changed. This test used to open the menu
    // and assert three ?type= links; asserting the row navigates straight to the untyped form is the same
    // question asked of the new shape — can a creator with an empty feed still start creating?
    [Fact]
    public void EmptyCreatorFeed_DrawsNoCreateRow()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyCreatorFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // The create affordance is the round key of the head (D52-K3/K4), not a row: an empty creator feed draws no create row (owner 06.11 — the keys exist, they are not repeated).
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty")));
        Assert.Empty(cut.FindAll("a.asr"));
        Assert.Empty(cut.FindAll("button.asr"));
    }

    // #13554 — «Розклад» is not a feed: its empty cell says the schedule is empty (board SpaceEmpty), for the space and for the teacher.
    [Theory]
    [InlineData(FeedGroupPolicy.StudioId, FeedRole.Host, AppFacet.Host)]
    [InlineData(FeedGroupPolicy.ScheduleId, FeedRole.Teacher, AppFacet.Teacher)]
    public void EmptySchedule_SaysTheScheduleIsEmpty(string groupId, FeedRole role, AppFacet facet)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyScheduleFeedStore(groupId, role));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        ViewAs(facet);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, facet == AppFacet.Host ? FlowOSRoles.Host : FlowOSRoles.Teacher),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal("The schedule is empty", cut.Find(".fd-empty-msg").TextContent.Trim()));
    }

    private sealed class EmptyScheduleFeedStore(string groupId, FeedRole role) : IActiveFeedStore
    {
        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([new FeedGroup(groupId, "Feed.GroupSchedule", AllowsCreate: true, role, Empty)]);
    }

    // #6551 — /admin/schedule/new resolves the tenant from the claims and refuses an account with none, so a
    // studio-less teacher's create row must go to the venue-less form or it is a 403 on every tap.
    [Fact]
    public void EmptyCreatorFeed_TeacherWithNoTenant_DrawsNoCreateRow()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyCreatorFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty")));

        Assert.Empty(cut.FindAll("a.asr"));
    }

    // #7363 (D16-E2) — a student whose «Актуальне» is empty over the whole of the past and the year ahead sees the
    // first-launch block; one with any class in it does not.
    [Fact]
    public void StudentActual_EmptyEverywhere_ShowsTheFirstLaunchBlock()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new WindowCapturingFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        ViewAs(AppFacet.Student);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.True(cut.FindAll("[data-testid=first-launch]").Count > 0, cut.Markup));
        Assert.Empty(cut.FindAll(".fd-empty"));
    }

    [Fact]
    public void StudentActual_WithAClass_DoesNotShowTheFirstLaunchBlock()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ActualWithPastFeedStore(FeedRole.Student));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        ViewAs(AppFacet.Student);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd")));
        Assert.Empty(cut.FindAll("[data-testid=first-launch]"));
    }

    // #3334 — the client/student Актуальне reads as a flat LIVING STREAM: the drum carries .fd--stream
    // (retiring the «зараз» foreshortening); each row is the class row and keeps its time.
    [Fact]
    public void StudentFeed_IsAFlatStream_AndEachRowKeepsItsTime()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ActualWithPastFeedStore(FeedRole.Student));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        // The drum is a stream, and the finished class carries no past-mark — but still says WHEN it was.
        Assert.Single(cut.FindAll(".fd.fd--stream"));
        Assert.NotEmpty(cut.FindAll(".fd-item .cr-t"));
    }

    // The other side of the scoping: the host operational commitment feed reaches the SAME generic drum
    // and keeps the timeline — no .fd--stream, and a finished class still wears «Відбулося» (§6c).
    [Fact]
    public void HostCommitmentFeed_KeepsTheDrum_AndMarksFinishedRows()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ActualWithPastFeedStore(FeedRole.Host));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        Assert.Empty(cut.FindAll(".fd--stream"));
        Assert.Single(cut.FindAll(".cr-s--ended"));
    }

    // #5941 shipped the persistent marker for exactly the 3 roles that ever reach FeedPage's generic
    // drum branch — Student/Teacher/Host, the only ones with no dedicated render branch of their own.
    // #6198 (owner ruling) retires it there too: all three have always carried the period picker
    // (HasTimelineAxis), so the separator is now unconditionally suppressed — the `data-fd-now`
    // ATTRIBUTE (feed-focus.js's scroll target) stays, since it is a separate, invisible mechanism
    // #6198 does not touch.
    [Fact]
    public void ActualFeed_CarriesNoNowMarkerSeparator_ButKeepsTheScrollFocusAttribute()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new ActualWithPastFeedStore(FeedRole.Host));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        Assert.Empty(cut.FindAll(".fd .fd-now"));
        Assert.Equal("true", cut.Find(".fd .fd-item").GetAttribute("data-fd-now"));
    }

    private sealed class EmptyCreatorFeedStore : IActiveFeedStore
    {
        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: true, FeedRole.Host, Empty),
        ]);
    }

    // #2890 — the teacher «Колаборації» working link, re-homed from the retired «Роль і студії» settings
    // category as a persistent teacher-feed assist row. Teacher-only: a host feed must NOT show it.
    [Fact]
    public void TeacherFeed_ShowsCollaborationsAssistRow()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyTeacherFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        ViewAs(AppFacet.Teacher);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() =>
            Assert.Contains(cut.FindAll("a"), a => a.GetAttribute("href") == "/practitioner/collaborations"));
    }

    [Fact]
    public void HostFeed_DoesNotShowCollaborationsRow()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyCreatorFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // The Host creator feed never shows Колаборації (a teacher-only working surface).
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty")));
        Assert.DoesNotContain(cut.FindAll("a"), a => a.GetAttribute("href") == "/practitioner/collaborations");
    }

    private sealed class EmptyTeacherFeedStore : IActiveFeedStore
    {
        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: true, FeedRole.Teacher, Empty),
        ]);
    }

    private sealed class ShuffledActualFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items())),
        ]);

        // Deliberately unsorted input — the page must impose the descending «зараз» axis itself.
        private static IReadOnlyList<IEventFeedItem> Items()
        {
            var now = DateTimeOffset.UtcNow;
            return
            [
                new TestEventItem(Guid.NewGuid(), "Soon", now.AddHours(1), now.AddHours(2),
                    "My Studio", null, 0, null, null),
                new TestEventItem(Guid.NewGuid(), "Past", now.AddDays(-2), now.AddDays(-2).AddHours(1),
                    "My Studio", null, 0, null, null),
                new TestEventItem(Guid.NewGuid(), "Future", now.AddDays(3), now.AddDays(3).AddHours(1),
                    "My Studio", null, 0, null, null),
            ];
        }
    }

    private sealed class SingleItemFeedStore(Guid slotId) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([MakeItem()]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([MakeItem()])),
        ]);

        private TestEventItem MakeItem() =>
            new(slotId, "Yoga Flow", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null);
    }

    // #6198 — a second, unrelated, always-empty group so the dock-leak regression above has somewhere
    // to switch TO. Its own content is irrelevant; the point is that it is a DIFFERENT group on the
    // SAME route, which is exactly the shape ExitIfForeign's path-only comparison cannot see.
    private sealed class SlotAndEmptyGroupFeedStore(Guid slotId) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([MakeItem()]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([MakeItem()])),
            new FeedGroup("test-second", "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
        ]);

        private TestEventItem MakeItem() =>
            new(slotId, "Yoga Flow", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null);
    }

    private sealed class MultiItemFeedStore(int count) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items())),
        ]);

        private IReadOnlyList<IEventFeedItem> Items() =>
        [
            .. Enumerable.Range(0, count).Select(i => new TestEventItem(
                Guid.NewGuid(), $"Yoga Flow {i}",
                DateTimeOffset.UtcNow.AddHours(i + 1), DateTimeOffset.UtcNow.AddHours(i + 2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null)),
        ];
    }

    // #3334 — a populated Актуальне feed for ONE role, holding a single PAST class, so the living-stream
    // scoping can be asserted at both levels: the drum's .fd--stream (student only) and the row's
    // suppressed past-mark. The operational teacher/host commitment feeds reach the same generic drum and
    // must keep both the drum and the mark.
    private sealed class ActualWithPastFeedStore(FeedRole role) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, role,
                    (_, _) => Task.FromResult(Items())),
            ]);

        private static IReadOnlyList<IEventFeedItem> Items() =>
        [
            new TestEventItem(Guid.NewGuid(), "Finished Class",
                DateTimeOffset.UtcNow.AddHours(-3), DateTimeOffset.UtcNow.AddHours(-2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
        ];
    }

    // #6862 — Актуальне and the teacher/host schedule reach the GENERIC drum branch, which once never called
    // DayLabel: with the day word gone those rows carried no date at all. Dividers must render wherever the
    // displayed rows span two or more days, and only there. The span rule itself is FeedDayMarkerTests; this
    // is the markup half — a rule nobody calls is not a rule.
    [Theory]
    [InlineData(FeedRole.Student, 1, 2, 2)]
    [InlineData(FeedRole.Teacher, 1, 2, 2)]
    [InlineData(FeedRole.Student, 1, 1, 0)]
    public void GenericBranch_RendersADayDivider_ForEachDay_OnlyWhenRowsSpanTwoDays(
        FeedRole role, int firstDayOffset, int secondDayOffset, int expectedDividers)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MultiDayFeedStore(role, firstDayOffset, secondDayOffset));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));
        Assert.Equal(expectedDividers, cut.FindAll(".fd-day").Count);
        Assert.Empty(cut.FindAll(".fc-rwhen"));
    }

    private sealed class MultiDayFeedStore(FeedRole role, int firstDayOffset, int secondDayOffset) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, role,
                    (_, _) => Task.FromResult(Items())),
            ]);

        // Noon UTC is the same calendar day in the studio's zone, so two offsets are two distinct days.
        private IReadOnlyList<IEventFeedItem> Items()
        {
            var noon = DateTimeOffset.UtcNow.Date.AddHours(12);
            return
            [
                new TestEventItem(Guid.NewGuid(), "First Class",
                    noon.AddDays(firstDayOffset), noon.AddDays(firstDayOffset).AddHours(1),
                    "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
                new TestEventItem(Guid.NewGuid(), "Second Class",
                    noon.AddDays(secondDayOffset).AddHours(1), noon.AddDays(secondDayOffset).AddHours(2),
                    "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
            ];
        }
    }

    // Two cells that BOTH carry a time axis, so switching between them re-centres «зараз» (#2519). The
    // second cell is a plain student time-axis cell (FeedRole.Student, generic drum): the two feeds a
    // student actually rings between — Discover (#2519) and Обране (#2820, person-first) — are both
    // relationship feeds with no «зараз», so neither can stand in for the re-centre target here.
    private sealed class TwoTimeAxisFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items("Actual Item"));

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items("Actual Item"))),
            new FeedGroup(FeedGroupPolicy.FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items("Favorites Item"))),
        ]);

        private static IReadOnlyList<IEventFeedItem> Items(string title) =>
        [
            new TestEventItem(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
        ];
    }

    // #6198 / DEC-108 — «Обране»'s picker narrows only the followed studio's slot card (ten days out,
    // outside «Тиждень»); the followed PERSON with no class must survive the same narrowing.
    private sealed class EmptyFavoritesFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            ]);
    }

    private sealed class FavoritesPeriodFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites,
                    (_, _) => Task.FromResult(Items())),
            ]);

        private static IReadOnlyList<IEventFeedItem> Items()
        {
            var now = DateTimeOffset.UtcNow;
            return
            [
                new PractitionerFeedItemDto(
                    Guid.NewGuid(), "Followed Person", AvatarRef: null, Disciplines: ["Hatha"], Element: null,
                    City: "Київ", Classes: [], ProfileCreatedUtc: now.AddDays(-30), SubLine: "Поки без занять"),
                new TestEventItem(Guid.NewGuid(), "Distant Studio Class", now.AddDays(10), now.AddDays(10).AddHours(1),
                    "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
            ];
        }
    }

    // #2820 — Обране is a MIXED, person-first cell: the followed PEOPLE (person cards, even class-less)
    // plus the followed STUDIOS' class slots. A single Favorites group carrying one of each proves both
    // legs render through the dedicated Favorites branch and the class-less person is not dropped.
    private sealed class MixedFavoritesFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Mixed());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites,
                (_, _) => Task.FromResult(Mixed())),
        ]);

        private static IReadOnlyList<IEventFeedItem> Mixed() =>
        [
            // A followed PERSON with NO upcoming class — the row FlowCard fills from the person card, its
            // Title falling back to «Поки без занять» (PractitionerFeedItemDto, #2696).
            new PractitionerFeedItemDto(
                Guid.NewGuid(), "Followed Person", AvatarRef: null, Disciplines: ["Hatha"], Element: null,
                City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow, SubLine: "Поки без занять"),
            // A followed STUDIO's upcoming class — it reaches the cell as a slot and renders as the space's row.
            new DiscoverySlotFeedItemDto(Guid.NewGuid(), "Studio Class", DateTimeOffset.UtcNow.AddHours(1),
                DateTimeOffset.UtcNow.AddHours(2), "My Studio", "my-studio", InstructorDisplayName: null,
                CapacityTotal: 0, AccentElementSlug: null, InstructorElement: null, InstructorAvatarRef: null),
        ];
    }

    // #2902 — returns «Актуальне» at index 1 (an edge cell is index 0), so a page defaulting to _groups[0]
    // would open on «Edge Item». Both cells are ordinary event feeds so either can render its item.
    private sealed class ActualNotFirstFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items("Actual Item"));

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites,
                (_, _) => Task.FromResult(Items("Edge Item"))),
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items("Actual Item"))),
        ]);

        private static IReadOnlyList<IEventFeedItem> Items(string title) =>
        [
            new TestEventItem(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
        ];
    }

    // The ring is gone from every cell but a space's three (owner 2026-10-22), so a test reaches another cell the way a person does — from the Меню's tile, which is `?group=<id>`.
    private void GoTo(string group)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", group));
    }

    private sealed class TwoGroupFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items("Actual Item"));

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items("Actual Item"))),
            // #2519 — Discover projects PEOPLE, not slots: the cell renders PractitionerFeedItemDto rows,
            // so a slot item here would render nothing at all. The row's essence line is the person's
            // name, which is what the test asserts on.
            new FeedGroup(FeedGroupPolicy.FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites,
                (_, _) => Task.FromResult(Practitioners("Favorites Item"))),
        ]);

        private static IReadOnlyList<IEventFeedItem> Practitioners(string name) =>
        [
            new PractitionerFeedItemDto(
                Guid.NewGuid(), name, AvatarRef: null, Disciplines: ["Hatha"], Element: null, City: "Київ",
                Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow, SubLine: "Поки без занять"),
        ];

        private static IReadOnlyList<IEventFeedItem> Items(string title) =>
        [
            new TestEventItem(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null),
        ];
    }

    // Актуальне with a real «зараз» axis — two future commitments, two in the past week — so a test can
    // tell which row is nearest now (#2283). +1h is unambiguously closest on either side.
    private sealed class TimeAxisFeedStore : IActiveFeedStore
    {
        public const string NowTitle = "Nearest Now";

        private int _loads;

        /// <summary>How many times the page has asked the cell's group for its rows — the event a test can wait for instead of a window.</summary>
        public int Loads => Volatile.Read(ref _loads);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) =>
                {
                    Interlocked.Increment(ref _loads);
                    return Task.FromResult(Items());
                }),
        ]);

        private static IReadOnlyList<IEventFeedItem> Items()
        {
            var now = DateTimeOffset.UtcNow;
            return
            [
                Item("Far Future", now.AddDays(3)),
                Item(NowTitle, now.AddHours(1)),
                Item("Recent Past", now.AddHours(-4)),
                Item("Week Ago", now.AddDays(-6)),
            ];
        }

        private static TestEventItem Item(string title, DateTimeOffset start) =>
            new(Guid.NewGuid(), title, start, start.AddHours(1),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null);
    }

    // #6190 — the confirmed live repro: a chronological non-Student cell (Заняття), used to prove the
    // period control is now offered there instead of the empty plate.
    private sealed class SlotsFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.SlotsId, "Feed.GroupSlots", AllowsCreate: false, FeedRole.Slots,
                (_, _) => Task.FromResult(Items())),
        ]);

        private static IReadOnlyList<IEventFeedItem> Items() =>
        [
            new SlotFeedItem(
                new ScheduleSlotDto(Guid.NewGuid(), "Вечірня практика", DateTimeOffset.UtcNow.AddDays(1),
                    DateTimeOffset.UtcNow.AddDays(1).AddHours(1), 10, "Open"),
                "Відкрито"),
        ];
    }

    private sealed class WindowCapturingFeedStore : IActiveFeedStore
    {
        public DateTimeOffset? CapturedFrom { get; private set; }
        public DateTimeOffset? CapturedTo { get; private set; }

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>(
            [
                new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                    (from, to) =>
                    {
                        // The first read is the page's window; a later, wider one is the first-launch check (#7363).
                        CapturedFrom ??= from;
                        CapturedTo ??= to;
                        return Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);
                    }),
            ]);
    }

    private sealed record TestEventItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.Location => null;
    }

    private sealed class FixedAssistProvider(FeedAssistSet set) : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => set;
    }

    // #7162 — one create act per feed: the cell already renders the «Додати подію» row, so the provider's
    // create cards beside it are the same act under a second name and are dropped.
    [Theory]
    [InlineData(false, "/admin/schedule/new")]
    [InlineData(true, "/admin/schedule/new")]
    public void EmptyCreatorFeed_RepeatsNoCreateAffordance(bool withTenant, string createHref)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyCreatorFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new FixedAssistProvider(new FeedAssistSet(
        [
            new FeedAssistCard("add", "", "FeedAssist.Create.Title", "/admin/schedule/new"),
        ])));
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        ViewAs(AppFacet.Host);

        var claims = new List<Claim>
        {
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, FlowOSRoles.Host),
        };
        if (withTenant) claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // The create affordance is the head's key now; neither a row nor the empty-state card repeats it (owner 06.11).
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty")));
        Assert.Empty(cut.FindAll("a.asr"));
        Assert.True(cut.FindAll($"a[href='{createHref}']").Count == 0, string.Join("\n", cut.FindAll($"a[href='{createHref}']").Select(a => a.OuterHtml)));
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    // #2004 — EventDetail (rendered in the drill-in slot) needs these; free, non-booked state.
    private sealed class FakeEventDetailClient : FlowOS.Web.Scheduling.IEventDetailClient
    {
        // #4344 — production's own window, not a convenient one: a stub returning Zero would let every
        // fixture keep its cancel key and hide the gate this suite is meant to exercise.
        public TimeSpan CancellationWindow => TimeSpan.FromHours(24);

        // #5569 — this suite drives the FEED, never EventDetail's booking step, so the flow it reports
        // decides nothing here. StudioOnly is the answer that promises nothing.
        public Task<FlowOS.Web.Payments.BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Payments.BookingPayFlow.StudioOnly);
        public Task<FlowOS.Web.Scheduling.EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Scheduling.EventDetailViewModel?>(new FlowOS.Web.Scheduling.EventDetailViewModel(
                slotId, "Vinyasa", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "Studio", Guid.NewGuid(), "Olena Focus", Guid.NewGuid(), 12, 6, "BookingOpen", null, null));

        public Task<FlowOS.Web.Scheduling.RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, FlowOS.Web.Scheduling.BookingPayTiming timing, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Scheduling.RegisterOutcome.Booked);
        public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(false);
        public Task<FlowOS.Web.Scheduling.RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Scheduling.RegisterOutcome.Waitlisted);
        public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult<Guid?>(null);
        public Task<FlowOS.Web.Booking.TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(FlowOS.Web.Booking.TrialEligibility.None);
        public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult((false, false));
        public Task<FlowOS.Web.Scheduling.CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Web.Scheduling.CancelOutcome.Cancelled);
        public Task<FlowOS.Web.Scheduling.BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Scheduling.BookingPaymentState?>(null);
        public Task<FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult?> InitiateBookingPaymentAsync(
            Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
            string returnUrl, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult?>(null);
        public Task<FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken ct)
            => Task.FromResult<FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult?>(null);
        public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?>(null);
    }

    private sealed class NullFollowClient(bool followsAnyone = false, Task<bool>? pending = null) : FlowOS.Web.Student.IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => pending ?? Task.FromResult(followsAnyone);
    }

    // #2276 — EventDetail's new host-only "Почати заняття" dock key needs this injected; the feed
    // never exercises it (no host-role user in these tests), so every call is unreachable here.
    private sealed class NullAttendanceAdminClient : FlowOS.Web.Attendance.IAttendanceAdminClient
    {
        public Task<bool> ActsAsHostAsync(Guid tenantId, Guid slotId, Guid actorId, CancellationToken ct) => Task.FromResult(false);

        public Task<bool> MayConductAsync(Guid? tenantId, Guid slotId, Guid actorId, CancellationToken ct) => Task.FromResult(false);
        public Task<FlowOS.Web.Attendance.OpenOccurrenceResult> OpenOccurrenceForSlotAsync(Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid? tenantId, Guid slotId, Guid sealedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterDto> GetRosterForSlotAsync(Guid? tenantId, Guid slotId, CancellationToken ct, Guid? viewerActorId = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus>> GetOccurrenceStatusesForSlotsAsync(
            Guid? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> RecordStudentPresentAsync(Guid? tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> RecordTeacherPresentAsync(Guid? tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.MarkAllPresentResult> MarkAllStudentsPresentAsync(Guid? tenantId, Guid occurrenceId, Guid recordedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> ConfirmOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> DeclineOwnPresenceAsync(Guid? tenantId, Guid occurrenceId, Guid actorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> RecordPartNotFulfilledAsync(Guid? tenantId, Guid occurrenceId, FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, Guid recordedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> AddWalkInAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.RosterActionResult> RemoveWalkInAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        public Task<FlowOS.Web.Attendance.RosterActionResult> AddWalkInAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid byActorId, CancellationToken ct, Guid? membershipId = null)
            => Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        public Task<FlowOS.Web.Attendance.RosterActionResult> CorrectPresenceAfterSealAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, bool present, Guid byActorId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        public Task<FlowOS.Web.Attendance.RosterActionResult> RetractPresenceAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid ruledByActorId, CancellationToken ct)
            => Task.FromResult(FlowOS.Web.Attendance.RosterActionResult.Success());
        public Task<FlowOS.Web.Attendance.RosterActionResult> RemoveWalkInAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid removedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<FlowOS.Web.Attendance.WalkInCandidateDto>> SearchWalkInCandidatesAsync(Guid tenantId, string searchTerm, IReadOnlyCollection<Guid> excludeActorIds, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Attendance.AnonymousVisitorResult> AddAnonymousVisitorWalkInAsync(Guid tenantId, Guid occurrenceId, string? displayLabel, Guid recordedByActorId, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    // D52-N1 / #9332 (supersedes #2072) — there is no active role: a person holding BOTH creator roles opens on the default view, the space's ring, and never on
    // the union of the two. The teaching cells stay one `?group=` away, under the page's lens.
    [Fact]
    public void Feed_ForAPersonHoldingBothCreatorRoles_OpensOnTheSpacesRing_NeverTheUnion()
    {
        var store = new RoleAwareFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(FlowOSRoles.Host, store.LastRoles);
            Assert.DoesNotContain(FlowOSRoles.Teacher, store.LastRoles);
        });
    }

    // #2419 — .me-shell must not narrow/center before FlowMasterDetail's own sheet↔split-pane
    // breakpoint (768px, also the value docs/ui/pages/me/feed/spec.md documents); the previous 760px
    // inset the shell ~120px before the real desktop layout engaged.
    [Fact]
    public void MeShell_NarrowsAt768_NotEarlier()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css");
        Assert.True(File.Exists(path), $"FeedPage.razor.css not found at {path}");
        var css = File.ReadAllText(path);

        Assert.Contains("@media (min-width: 768px)", css);
        Assert.DoesNotContain("@media (min-width: 760px)", css);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    private sealed class RoleAwareFeedStore : IActiveFeedStore
    {
        public int GetGroupsCalls { get; private set; }
        public IReadOnlyList<string> LastRoles { get; private set; } = [];

        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            GetGroupsCalls++;
            LastRoles = [.. roles];
            return Task.FromResult<IReadOnlyList<FeedGroup>>([.. FeedGroupPolicy.Resolve(roles)
                .Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role, Empty))]);
        }
    }

    [Fact]
    public void Practitioners_WithNoClassComing_StandByName_NotByTheDayTheirProfileWasMade()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new UnscheduledPractitionersFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.PractitionersId));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Contains("Яна", cut.Markup));
        Assert.True(cut.Markup.IndexOf("Анна", StringComparison.Ordinal) < cut.Markup.IndexOf("Яна", StringComparison.Ordinal));
    }

    // #4374 — the Discover/Practitioners branch used to render straight off `_items`, bypassing the
    // `Visible` search filter every other Visible-based branch (Slots, Bookings, ...) already applies:
    // a query that matched one row, and one that matched none, both left the unfiltered list on screen.
    [Fact]
    public void Practitioners_Search_FiltersRowsByName()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TwoPractitionersFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.PractitionersId));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.Contains("Маргарита", cut.Markup));
        Assert.Contains("Інший", cut.Markup);

        SearchFeedFor("Маргарита");

        // A matching query narrows the list to only the matching row.
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Маргарита", cut.Markup);
            Assert.DoesNotContain("Інший", cut.Markup);
        });

        SearchFeedFor("zzzznonexistentxyz");

        // A non-matching query drops every row, not the unfiltered list.
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Маргарита", cut.Markup);
            Assert.DoesNotContain("Інший", cut.Markup);
        });
    }

    // #4446 — same defect as #4374, five more branches: NewStudents, Favorites, Spaces, Payments,
    // Achievements, Content all rendered straight off `_items`, bypassing the `Visible` search filter.
    [Fact]
    public void NewStudents_Search_FiltersRowsByName()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TwoNewStudentsFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.NewStudentsId));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.Contains("Іван Коваль", cut.Markup);

        SearchFeedFor("Марта");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Марта Дорошенко", cut.Markup);
            Assert.DoesNotContain("Іван Коваль", cut.Markup);
        });

        SearchFeedFor("zzzznonexistentxyz");

        // A non-matching query drops every row, not the unfiltered list — and must NOT show the
        // "AllWelcomed" empty message (nobody was welcomed here; the search just matched nothing).
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Марта Дорошенко", cut.Markup);
            Assert.DoesNotContain("Іван Коваль", cut.Markup);
        });
        Assert.Empty(cut.FindAll(".fd-empty"));
    }

    // D52-E14 (#10828 layer 5, owner 19.11) — a row of the teacher's «Нові учні» opens the card of that student (board MyStudentCard, a page), not the sheet StudentDetail,
    // and the list has no «welcomed» bucket any more: the greeting is a template of the conversation. The control is the cell without a row, which opens nothing.
    [Fact]
    public void NewStudents_ARowOpensTheStudentCard_NotASheet()
    {
        var studentId = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new SingleNewStudentFeedStore(studentId));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.NewStudentsId));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.Contains("Марта Дорошенко", cut.Markup));
        Assert.DoesNotContain("/practitioner/students/", nav.Uri, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".fd-ns-welcomed"));

        cut.Find(".fc-card--clickable").Click();

        // The click is queued, not run, while the renderer is busy with a late load of the page (#13697).
        cut.WaitForAssertion(() => Assert.EndsWith($"/practitioner/students/{studentId}", nav.Uri, StringComparison.Ordinal));
        Assert.DoesNotContain("/admin/crm", cut.Markup, StringComparison.Ordinal);
    }

    // #6645 — a genuinely empty «Учні» used to dead-end on the bare «Ваша стрічка ще порожня». It now offers
    // the teacher's own public profile (share + open) — never the Host-only /admin/crm (#6502).
    [Fact]
    public void NewStudents_Empty_WithProfile_OffersShareAndProfileRows()
    {
        var cut = RenderEmptyNewStudents(ownProfileSlug: "maria-yoga");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".asr"));
            Assert.Contains("Share your profile", cut.Find("button.fha-cell").GetAttribute("aria-label"));
            Assert.Equal(["/practitioner/students?add=true", "/p/maria-yoga"],
                cut.FindAll("a.fha-cell").Select(a => a.GetAttribute("href")!).ToArray());
            Assert.Single(cut.FindAll(".fd-empty"));
            Assert.DoesNotContain("/admin/crm", cut.Markup);
        });
    }

    [Fact]
    public void NewStudents_Empty_WithoutProfile_StillOffersThePersonalInvite()
    {
        var cut = RenderEmptyNewStudents(ownProfileSlug: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".asr"));
            var keys = cut.FindAll(".fha-cell");
            Assert.Single(keys);
            Assert.Equal("/practitioner/students?add=true", keys[0].GetAttribute("href"));
            Assert.Single(cut.FindAll(".fd-empty"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEmptyNewStudents(string? ownProfileSlug)
    {
        // The empty cell's late assist render lets FlowRing's attach surface (same as FeedPageItemDeepLinkTests).
        JSInterop.SetupModule($"./js/flow-ring.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        var practitioners = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>();
        var profile = ownProfileSlug is null
            ? null
            : new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Марія", ownProfileSlug, "Active", [], [], null, null, DateTimeOffset.UtcNow);
        NSubstitute.SubstituteExtensions.Returns(
            practitioners.GetOwnProfileAsync(NSubstitute.Arg.Any<PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(profile));
        Services.AddSingleton(practitioners);
        Services.AddScoped<IActiveFeedStore>(_ => new EmptyNewStudentsFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.NewStudentsId));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void Favorites_Search_FiltersRowsByName()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MixedFavoritesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", FeedGroupPolicy.FavoritesId));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());
        cut.WaitForAssertion(() => Assert.Contains("Followed Person", cut.Markup));
        Assert.Contains("Studio Class", cut.Markup);

        SearchFeedFor("Studio Class");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Studio Class", cut.Markup);
            Assert.DoesNotContain("Followed Person", cut.Markup);
        });

        SearchFeedFor("zzzznonexistentxyz");

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Studio Class", cut.Markup);
            Assert.DoesNotContain("Followed Person", cut.Markup);
        });
    }

    private sealed class TwoNewStudentsFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Students());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.NewStudentsId, "Feed.GroupNewStudents", AllowsCreate: false, FeedRole.NewStudents,
                    (_, _) => Task.FromResult(Students())),
            ]);

        private static IReadOnlyList<IEventFeedItem> Students() =>
        [
            new NewStudentFeedItem(Guid.NewGuid(), "Марта Дорошенко", "Hatha", null, null, DateTimeOffset.UtcNow.AddDays(-1), true),
            new NewStudentFeedItem(Guid.NewGuid(), "Іван Коваль", "Vinyasa", null, null, DateTimeOffset.UtcNow.AddDays(-2), true),
        ];
    }

    private sealed class EmptyNewStudentsFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.NewStudentsId, "Feed.GroupNewStudents", AllowsCreate: false, FeedRole.NewStudents,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            ]);
    }

    private sealed class SingleNewStudentFeedStore(Guid studentId) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Students());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.NewStudentsId, "Feed.GroupNewStudents", AllowsCreate: false, FeedRole.NewStudents,
                    (_, _) => Task.FromResult(Students())),
            ]);

        private IReadOnlyList<IEventFeedItem> Students() =>
        [
            new NewStudentFeedItem(studentId, "Марта Дорошенко", "Hatha", null, null, DateTimeOffset.UtcNow.AddDays(-1), true),
        ];
    }

    // #11449 (F5) — the teachers with no class coming have no clock (their FeedTime is the day the profile was made): they stand by the name the card shows.
    private sealed class UnscheduledPractitionersFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Practitioners());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.PractitionersId, "Feed.GroupPractitioners", AllowsCreate: false, FeedRole.Practitioners,
                    (_, _) => Task.FromResult(Practitioners())),
            ]);

        private static IReadOnlyList<IEventFeedItem> Practitioners() =>
        [
            new PractitionerFeedItemDto(
                Guid.NewGuid(), "Яна", AvatarRef: null, Disciplines: ["Hatha"], Element: null, City: "Київ",
                Classes: [], ProfileCreatedUtc: new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero), SubLine: "Поки без занять"),
            new PractitionerFeedItemDto(
                Guid.NewGuid(), "Анна", AvatarRef: null, Disciplines: ["Vinyasa"], Element: null, City: "Львів",
                Classes: [], ProfileCreatedUtc: new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero), SubLine: "Поки без занять"),
        ];
    }

    private sealed class TwoPractitionersFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Practitioners());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.PractitionersId, "Feed.GroupPractitioners", AllowsCreate: false, FeedRole.Practitioners,
                    (_, _) => Task.FromResult(Practitioners())),
            ]);

        private static IReadOnlyList<IEventFeedItem> Practitioners() =>
        [
            new PractitionerFeedItemDto(
                Guid.NewGuid(), "Маргарита", AvatarRef: null, Disciplines: ["Hatha"], Element: null, City: "Київ",
                Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow, SubLine: "Поки без занять"),
            new PractitionerFeedItemDto(
                Guid.NewGuid(), "Інший", AvatarRef: null, Disciplines: ["Vinyasa"], Element: null, City: "Львів",
                Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow, SubLine: "Поки без занять"),
        ];
    }
}
