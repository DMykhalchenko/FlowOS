using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #1985 — the calendar shows ALL of an actor's events (the aggregate loader: student bookings +
// teacher classes + host studio events), not just the student/participation feed. Otherwise a
// teacher/host's own created events never appear on their calendar.
public sealed class CalendarPageTests : FlowOSTestContext
{
    [Fact]
    public async Task Calendar_RendersEventsFromAggregateLoader_NotStudentOnly()
    {
        var today = StudioToday;
        // The student-only loader is EMPTY; the aggregate (all the actor's feeds) carries the created
        // event. If the page still used GetLoader (student-only), today's cell would have no line.
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Teacher class", today)));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        Assert.Single(todayCell.QuerySelectorAll(".fcal-line"));
    }

    // #8849 / D52-C8 — a create form returns to /calendar with the class's date and id: one toast offers it, and a plain visit to the calendar shows none.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Calendar_ToastsOnlyWhenAFormHasJustCreatedAClass(bool justCreated)
    {
        var today = StudioToday;
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Teacher class", today)));
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            justCreated ? CreatedItem.CalendarHref(today, Guid.NewGuid()) : "/calendar");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var toast = Services.GetRequiredService<ShellNotices>().Toast;
        Assert.Equal(justCreated, toast is not null);
    }

    // #2564 — space authoring belongs to Settings and the host wizard, not the calendar. Regression
    // guard for the retired cal-nav-link to /practitioner/venues: even a Host-facet render (tenant_id
    // claim present) must offer no hall-authoring control.
    [Fact]
    public async Task Calendar_HostFacet_OffersNoHallAuthoringControl()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Class", StudioToday)));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        Assert.Empty(cut.FindAll("a[href='/practitioner/venues']"));
        Assert.Empty(cut.FindAll(".cal-nav-link"));
    }

    // #3302 — the drill-in is date → day-panel → EventDetail, so re-opening the day-panel steps BACK to
    // the middle rung: the detail below it belongs to the day that is no longer selected. Left open, the
    // page holds an invalid state with two symptoms — the detail freezes on the previous day's class
    // («зависла»), and on wide the calendar's grid+panel columns are squeezed into FlowMasterDetail's
    // 340px master, so the month grid overflows behind the panel. The other direction (opening a class
    // closes the panel) was already enforced in FlowCalendar.SelectItem.
    [Fact]
    public async Task Calendar_SelectingAnotherDay_ClosesTheDetailOfThePreviousDay()
    {
        var today = StudioToday;
        // Another day of the SAME month, so both cells are in one rendered grid.
        var otherDay = today.Day == 1 ? today.AddDays(1) : today.AddDays(-1);

        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(
            MakeItem("Today's class", today),
            MakeItem("Other day's class", otherDay)));
        UseEventDetailStubs();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        // The default today-focus already lists today's class; open its EventDetail from that row.
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr").Count > 0);
        await cut.Find(".fcal-panel .cdr").ClickAsync(new());

        await cut.WaitForStateAsync(() => cut.FindAll(".ev-shell").Count > 0);
        Assert.Empty(cut.FindAll(".fcal-panel"));

        var otherCell = cut.FindAll(".fcal-cell")
            .First(c => c.GetAttribute("aria-label") == otherDay.ToString("d MMMM"));
        await otherCell.ClickAsync(new());

        cut.WaitForAssertion(() =>
        {
            // The day-panel is the open drill-in step…
            Assert.Single(cut.FindAll(".fcal-panel"));
            // …and nothing deeper is open beside it.
            Assert.Empty(cut.FindAll(".ev-shell"));
            Assert.Empty(cut.FindAll(".fmd-detail-open"));
        });
    }

    // #6369 — reported on prod: the trust-closing row («Чи змінила ця подія вашу довіру?») opened EventDetail
    // with «event not found». Its Id is the ACT (OccurrenceId), not a slot, so it must open the closing form
    // the way the same row does in Стрічка (FeedPage.OpenItem, #2601) — the calendar spec's parity rule.
    [Fact]
    public async Task Calendar_TrustClosingRow_OpensTheClosingForm_NotEventDetail()
    {
        var sealedAt = ComingUpUtc();
        var occurrenceId = Guid.NewGuid();

        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(
            new TrustReflectionFeedItem(occurrenceId, Guid.NewGuid(), "Closed class", "Studio", sealedAt)));
        UseEventDetailStubs();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr").Count > 0);
        await cut.Find(".fcal-panel .cdr").ClickAsync(new());

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() =>
        {
            Assert.EndsWith($"/me/close/{occurrenceId}", nav.Uri);
            Assert.Empty(cut.FindComponents<EventDetail>());
        });
    }

    // #6219 — reported live: open a class from the calendar, tap «Назад», and «Додати запис» stayed
    // stuck on the dock, pointing at a detached EventDetail instance. Root cause: EventDetail used to
    // implement BOTH IDisposable and IAsyncDisposable, and ComponentState.DisposeAsync's own comment
    // says why that is never safe — "we prefer the async overload" — so the framework called
    // DisposeAsync() ONLY and silently skipped the Dispose() that held Dock.Exit(_dockToken). Repro via
    // the dock's own Exit key (DockKey.Exit → EventDetail.CloseAsync → OnClose →
    // CalendarPage.ClearSelection), the exact path the report used, through the REAL renderer removal —
    // not a direct Dispose()/DisposeAsync() call, which would not exercise the framework's own
    // IAsyncDisposable-vs-IDisposable dispatch this bug lived in.
    [Fact]
    public async Task Calendar_ClosingEventDetailViaDockBack_ClearsTheDock()
    {
        var today = StudioToday;
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Today's class", today)));
        UseEventDetailStubs();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr").Count > 0);
        await cut.Find(".fcal-panel .cdr").ClickAsync(new());

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.WaitForStateAsync(() => cut.FindAll(".ev-shell").Count > 0);
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));

        var backKey = dock.Current!.Keys!.Single(k => k.IconName == "back-arrow");
        await cut.InvokeAsync(() => backKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ev-shell"));
            Assert.Empty(cut.FindComponents<EventDetail>());
            Assert.Null(dock.Current);
        });
    }

    // #3302, the second reachable path — and the reason the reset does not hang off the day CLICK alone.
    // Opening a class from the Week barrel leaves the detail open; switching back to Місяць re-opens the
    // default today-focus panel with no click involved, landing in the same invalid state.
    [Fact]
    public async Task Calendar_ReturningToMonth_ClosesTheDetailOpenedFromTheWeekBarrel()
    {
        var today = StudioToday;
        Services.AddScoped<IActiveFeedStore>(_ => new AggregateOnlyFeedStore(MakeItem("Week class", today)));
        UseEventDetailStubs();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);

        // Тиждень is the segmented control's first item; open the class from the barrel.
        await cut.FindAll(".seg-item")[1].ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week .fc-card--clickable").Count > 0);
        await cut.Find(".fcal-week .fc-card--clickable").ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.FindAll(".ev-shell").Count > 0);

        // Back to Місяць — the today-focus panel re-opens on its own.
        await cut.FindAll(".seg-item").Last().ClickAsync(new());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fcal-panel"));
            Assert.Empty(cut.FindAll(".ev-shell"));
        });
    }

    // #3309 — the calendar's loader is scoped to the ACTIVE facet, and MainLayout restores the stored
    // facet asynchronously (#2583), so the page's first render routinely happens while the facet is still
    // unresolved and the loader is the Student one. FlowCalendar used to load only from
    // OnInitializedAsync, so that first loader was the ONLY one it ever called: a host with classes saw
    // «У цьому місяці немає подій» until paging a month forward and back happened to reload. The tell was
    // that the day-panel's Creator assist row was already right — affordances re-render, data does not.
    [Fact]
    public async Task Calendar_WhenTheFacetResolvesAfterFirstRender_ShowsTheEventsOfTheResolvedFacet()
    {
        var today = StudioToday;
        Services.AddScoped<IActiveFeedStore>(_ => new HostScopedFeedStore(MakeItem("Host class", today)));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        // No facet active yet — the Student-scoped loader carries nothing, so the grid renders empty.
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);
        Assert.Empty(cut.FindAll(".fcal-line"));

        // The stored facet lands — exactly what MainLayout does one render later.
        var facets = Services.GetRequiredService<ActiveFacetState>();
        await cut.InvokeAsync(() => facets.SetFacet(AppFacet.Host));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-line").Count > 0);
        Assert.Single(cut.FindAll(".fcal-cell--today").First().QuerySelectorAll(".fcal-line"));
    }

    // The other half of the #3309 contract: FlowCalendar reloads on a CHANGED loader reference, so this
    // page must not hand it a freshly-built delegate on every render — that would re-query the whole month
    // window per render. The scope behind the loader (actor, tenant, roles) is unchanged here, so a
    // re-render must produce no additional call.
    [Fact]
    public async Task Calendar_ReRenderWithTheSameScope_DoesNotReQueryTheWindow()
    {
        var today = StudioToday;
        var store = new CountingFeedStore(MakeItem("Class", today));
        Services.AddScoped<IActiveFeedStore>(_ => store);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CalendarPage>());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-line").Count > 0);
        Assert.Equal(1, store.Calls);

        // Two more renders of the page, changing nothing about the loader's scope. Blazor keeps the same
        // CalendarPage instance (same type, same position), so each one runs its OnParametersSetAsync —
        // which is where a loader rebuilt per render would hand FlowCalendar a new delegate.
        for (var i = 0; i < 2; i++)
        {
            cut.Render(parameters => parameters
                .Add(p => p.Value, authState)
                .AddChildContent<CalendarPage>());
        }

        Assert.Equal(1, store.Calls);
    }

    // EventDetail's own behaviour is covered by EventDetailPageTests; here it only has to RENDER (the
    // assertion is on whether the detail is OPEN, not on what it says), so its two clients the base
    // context does not already register are substitutes — no slot behind the id, «not found» body.
    private void UseEventDetailStubs()
    {
        Services.AddScoped(_ => Substitute.For<FlowOS.Web.Scheduling.IEventDetailClient>());
        Services.AddScoped(_ => Substitute.For<FlowOS.Web.Attendance.IAttendanceAdminClient>());
        Services.AddScoped(_ => Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());
    }

    // Student/participation feed empty; the aggregate carries the created event — so a test that sees
    // the event on the calendar proves the page reads the aggregate loader, not GetLoader.
    private sealed class AggregateOnlyFeedStore(params IEventFeedItem[] items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>(items);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([]);
    }

    // Carries its events ONLY for the Host facet's role set, so an empty calendar means the page loaded
    // with the pre-facet (Student) loader and never reloaded — the #3309 defect, not a bad fixture.
    private sealed class HostScopedFeedStore(params IEventFeedItem[] items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var scoped = roles.Contains(FlowOSRoles.Host) ? items : [];
            return (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>(scoped);
        }

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([]);
    }

    // Counts the WINDOW loads, not the loader builds: the delegate may be rebuilt freely, but each rebuild
    // that reaches FlowCalendar costs a query.
    private sealed class CountingFeedStore(params IEventFeedItem[] items) : IActiveFeedStore
    {
        public int Calls { get; private set; }

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => (_, _) =>
            {
                Calls++;
                return Task.FromResult<IReadOnlyList<IEventFeedItem>>(items);
            };

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([]);
    }

    private static TestCalItem MakeItem(string title, DateOnly date)
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 10, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), title, start, start.AddHours(1), "Studio", "wood", 0, null, null, FeedItemKind.Schedule);
    }

    private sealed record TestCalItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId, FeedItemKind Kind) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.Location => null;
    }
}
