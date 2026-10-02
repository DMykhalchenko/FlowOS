using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6172 — the top-bar search and the two predicates it shares with the feed. The feed cell a result opens
// must filter exactly as the search that found it did (FeedFilter, FeedWindowPolicy), so both are pinned
// here rather than only through FeedPage.
public sealed class FeedHeaderSearchTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 9, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset StartOfToday = new(2026, 9, 23, 21, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EndOfToday = new(2026, 9, 24, 21, 0, 0, TimeSpan.Zero);

    // A forward cell's rows (a slot, a booking) haven't happened yet when they're still worth showing, so
    // Today/Week look FORWARD from «зараз».
    [Theory]
    [InlineData(FeedPeriod.All, -3, true)]
    [InlineData(FeedPeriod.Today, -1, false)]
    [InlineData(FeedPeriod.Today, 2, true)]
    [InlineData(FeedPeriod.Today, 10, false)]
    [InlineData(FeedPeriod.Week, 10, true)]
    [InlineData(FeedPeriod.Week, 24 * 7 + 1, false)]
    [InlineData(FeedPeriod.Week, -1, false)]
    public void InPeriod_ForwardCells_LookForwardFromNow(FeedPeriod period, int hoursFromNow, bool expected)
    {
        var item = Row("Class", Now.AddHours(hoursFromNow));

        Assert.Equal(expected, FeedFilter.InPeriod(item, period, Now, StartOfToday, EndOfToday, forward: true));
    }

    // #6239 — a payment/client/order/… cell's rows always carry a creation/relationship timestamp in the
    // past, so a forward-only window would drop virtually every row. Today/Week look BACKWARD from «зараз»
    // for these instead. FeedFilter.LooksForward is what decides which of these two a given role gets.
    [Theory]
    [InlineData(FeedPeriod.All, -3, true)]
    [InlineData(FeedPeriod.Today, -3, true)]
    [InlineData(FeedPeriod.Today, -20, false)]
    [InlineData(FeedPeriod.Today, 1, false)]
    [InlineData(FeedPeriod.Week, -24 * 7 + 1, true)]
    [InlineData(FeedPeriod.Week, -24 * 7 - 1, false)]
    [InlineData(FeedPeriod.Week, 1, false)]
    public void InPeriod_BackwardCells_LookBackwardFromNow(FeedPeriod period, int hoursFromNow, bool expected)
    {
        var item = Row("Payment", Now.AddHours(hoursFromNow));

        Assert.Equal(expected, FeedFilter.InPeriod(item, period, Now, StartOfToday, EndOfToday, forward: false));
    }

    // #6239 — the role→direction rule itself: forward is the default (matching #6172's original shape),
    // and only the roles whose FeedTime is a creation/relationship stamp are named backward.
    [Theory]
    [InlineData(FeedRole.Payments, false)]
    [InlineData(FeedRole.Clients, false)]
    [InlineData(FeedRole.Orders, false)]
    [InlineData(FeedRole.Enrollments, false)]
    [InlineData(FeedRole.Content, false)]
    [InlineData(FeedRole.Achievements, false)]
    [InlineData(FeedRole.Notifications, false)]
    [InlineData(FeedRole.LearningPaths, false)]
    [InlineData(FeedRole.HostLeases, false)]
    [InlineData(FeedRole.Slots, true)]
    [InlineData(FeedRole.Bookings, true)]
    [InlineData(FeedRole.Student, true)]
    [InlineData(FeedRole.Discover, true)]
    [InlineData(FeedRole.Favorites, true)]
    [InlineData(FeedRole.Memberships, true)]
    public void LooksForward_MatchesTheDeclaredBackwardRoles(FeedRole role, bool expected) =>
        Assert.Equal(expected, FeedFilter.LooksForward(role));

    [Theory]
    [InlineData("yoga", true)]
    [InlineData("LOTUS", true)]
    [InlineData("Olena", true)]
    [InlineData("pilates", false)]
    public void MatchesText_ReadsTitleStudioAndInstructor_IgnoringCase(string query, bool expected)
    {
        var item = Row("Morning Yoga", Now, studio: "Lotus", instructor: "Olena K.");

        Assert.Equal(expected, FeedFilter.MatchesText(item, query));
    }

    [Fact]
    public void Windows_FollowEachCellsOwnAxis()
    {
        Assert.Equal((Now.AddHours(-12), Now.AddDays(7)), FeedWindowPolicy.For(Group(FeedGroupPolicy.ActualId, FeedRole.Student), Now));
        Assert.Equal((Now.AddDays(-90), Now), FeedWindowPolicy.For(Group("payments", FeedRole.Payments), Now));
        Assert.Equal((Now.AddDays(-365), Now), FeedWindowPolicy.For(Group("clients", FeedRole.Clients), Now));
        Assert.Equal((Now.AddDays(-90), Now.AddDays(90)), FeedWindowPolicy.For(Group("slots", FeedRole.Slots), Now));
        Assert.Equal((Now, Now.AddDays(90)), FeedWindowPolicy.For(Group("schedule", FeedRole.Teacher), Now));
    }

    [Fact]
    public async Task Search_GroupsMatchesByCell_CountsAll_AndShowsTheFirstThree()
    {
        var store = new StubStore(
            Group("a", FeedRole.Clients, _ => [.. Enumerable.Range(1, 5).Select(i => Row($"Olena {i}", Now.AddDays(-i)))]),
            Group("b", FeedRole.Payments, _ => [Row("Hatha 10-pack", Now)]),
            Group("c", FeedRole.Student, _ => [Row("Olena's class", Now)]));

        var hits = await NewSearch(store).SearchAsync(new PlatformActorId(Guid.NewGuid()), null, ["Student"], " olena ", CancellationToken.None);

        Assert.Equal(["a", "c"], hits.Select(h => h.GroupId));
        Assert.Equal(5, hits[0].Count);
        Assert.Equal(CrossFeedSearch.TopPerCell, hits[0].Top.Count);
        Assert.Equal("Olena 1", hits[0].Top[0].Title);
    }

    [Fact]
    public async Task Search_LoadsEachCellOverItsOwnWindow()
    {
        var asked = new List<(DateTimeOffset From, DateTimeOffset To)>();
        var store = new StubStore(Group("clients", FeedRole.Clients, w => { asked.Add(w); return []; }));

        await NewSearch(store).SearchAsync(new PlatformActorId(Guid.NewGuid()), null, ["Host"], "x", CancellationToken.None);

        var (from, to) = Assert.Single(asked);
        Assert.Equal(365, Math.Round((to - from).TotalDays));
    }

    [Fact]
    public async Task Search_ACellThatCannotLoad_DoesNotBlankTheOthers()
    {
        var store = new StubStore(
            Group("broken", FeedRole.Payments, _ => throw new InvalidOperationException("boom")),
            Group("ok", FeedRole.Clients, _ => [Row("Olena", Now)]));

        var hits = await NewSearch(store).SearchAsync(new PlatformActorId(Guid.NewGuid()), null, ["Host"], "olena", CancellationToken.None);

        Assert.Equal("ok", Assert.Single(hits).GroupId);
    }

    // #6267 — a folded cell is one ring cell, but each of its sub-views is searched and answered on its own:
    // otherwise the absorbed cell's rows would silently drop out of search. The default sub-view opens with
    // no ?view= (component-canon §6a-subview).
    [Fact]
    public async Task Search_ACellWithSubViews_AnswersPerSubView_AndNamesTheView()
    {
        var issued = Group("memberships", FeedRole.Memberships, _ => [Row("Olena — 8 visits", Now)], "Feed.ViewMembershipsIssued")
            with
        { ViewId = "issued" };
        var plans = Group("memberships", FeedRole.MembershipPlans, _ => [Row("Olena's plan", Now)], "Feed.ViewMembershipPlans")
            with
        { ViewId = "plans" };
        var cell = issued with { LabelKey = "Feed.GroupMemberships", ViewId = null, SubViews = [issued, plans] };

        var hits = await NewSearch(new StubStore(cell)).SearchAsync(new PlatformActorId(Guid.NewGuid()), null, ["Host"], "olena", CancellationToken.None);

        Assert.Equal(2, hits.Count);
        Assert.All(hits, h => Assert.Equal("memberships", h.GroupId));
        Assert.All(hits, h => Assert.Equal("Feed.GroupMemberships", h.LabelKey));
        Assert.Equal([null, "plans"], hits.Select(h => h.ViewId));
        Assert.Equal(["Feed.ViewMembershipsIssued", "Feed.ViewMembershipPlans"], hits.Select(h => h.ViewLabelKey));
    }

    [Fact]
    public void HeaderSearch_IsCollapsedToAnIcon_UntilTapped()
    {
        UseStore(new StubStore());
        var cut = RenderSearch();

        Assert.Empty(cut.FindAll("input"));
        cut.Find(".hs-open").Click();

        Assert.Single(cut.FindAll("input.hs-input"));
    }

    [Fact]
    public void Typing_SuggestsCellsByName_AndTheSearchEverywhereRow()
    {
        UseStore(new StubStore(Group("schedule", FeedRole.Teacher, _ => [], "Feed.GroupSchedule"),
            Group("favorites", FeedRole.Favorites, _ => [], "Feed.GroupFavorites")));
        var cut = RenderSearch();
        cut.Find(".hs-open").Click();

        cut.Find("input.hs-input").Input("sched");

        cut.WaitForAssertion(() => Assert.Equal("Schedule", cut.Find(".hs-row .hs-nm").TextContent.Trim()));
        Assert.DoesNotContain("Favorites", cut.Markup);
        Assert.Contains("Search “sched” in all feeds", cut.Find(".hs-run").TextContent);
    }

    [Fact]
    public void Enter_SearchesEveryCell_AndAGroupOpensItsCellFiltered()
    {
        UseStore(new StubStore(Group("clients", FeedRole.Clients, _ => [Row("Olena K.", Now), Row("Olga", Now)], "Feed.GroupFavorites")));
        var cut = RenderSearch();
        cut.Find(".hs-open").Click();
        cut.Find("input.hs-input").Input("olena");

        cut.Find("input.hs-input").KeyDown("Enter");

        cut.WaitForAssertion(() => Assert.Equal("1", cut.Find(".hs-gc").TextContent.Trim()));
        Assert.Contains("Olena K.", cut.Markup);
        Assert.DoesNotContain("Olga", cut.Markup);

        cut.Find(".hs-grp").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/me/feed?group=clients&q=olena", nav.Uri);
    }

    [Fact]
    public void NoMatch_SaysWhereItLooked()
    {
        UseStore(new StubStore(Group("clients", FeedRole.Clients, _ => [Row("Olga", Now)])));
        var cut = RenderSearch();
        cut.Find(".hs-open").Click();
        cut.Find("input.hs-input").Input("zzz");

        cut.Find("input.hs-input").KeyDown("Enter");

        cut.WaitForAssertion(() => Assert.Equal("Nothing found for “zzz” in your feeds.", cut.Find(".hs-note").TextContent.Trim()));
    }

    // The feed has no search box of its own, so a filter it is showing is held open here — and clearing it
    // here is what clears the filter.
    [Fact]
    public void OnAFilteredFeed_TheFieldHoldsTheFilter_AndClearingItDropsIt()
    {
        UseStore(new StubStore());
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/feed?group=clients&q=olena");
        var cut = RenderSearch();

        Assert.Equal("olena", cut.Find("input.hs-input").GetAttribute("value"));

        cut.Find(".hs-clear").Click();

        Assert.EndsWith("/me/feed?group=clients", nav.Uri);
    }

    [Fact]
    public void ElsewhereThanTheFeed_AQueryParameterDoesNotOpenTheSearch()
    {
        UseStore(new StubStore());
        Services.GetRequiredService<NavigationManager>().NavigateTo("/calendar?q=olena");

        var cut = RenderSearch();

        Assert.Empty(cut.FindAll("input"));
    }

    // #6394 — a navigation to a page without the top bar (/p/<slug>, LandingLayout) disposes this component
    // from inside the Router's own LocationChanged handler. The event's invocation list was captured before
    // that, so this component's handler still runs — after Dispose() had disposed the search's token source.
    // The subscriber registered first stands in for the Router, which subscribes before any page renders.
    // The navigation is raised on the renderer's dispatcher, as CircuitHost raises it, so InvokeAsync runs the
    // handler's body inline. bUnit swallows what a LocationChanged handler throws (neither NavigateTo nor the
    // renderer's UnhandledException sees it), so the observable is the one prod shares: a throw aborts the
    // invocation list, and a subscriber after this component never hears of the navigation.
    [Fact]
    public async Task ANavigationThatDisposesTheSearch_AfterASearch_StillReachesLaterSubscribers()
    {
        UseStore(new StubStore(Group("clients", FeedRole.Clients, _ => [Row("Olena K.", Now)])));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.LocationChanged += (_, _) => DisposeComponentsAsync().GetAwaiter().GetResult();
        var cut = RenderSearch();
        cut.Find(".hs-open").Click();
        cut.Find("input.hs-input").Input("olena");
        cut.Find("input.hs-input").KeyDown("Enter");
        cut.WaitForAssertion(() => Assert.Equal("1", cut.Find(".hs-gc").TextContent.Trim()));

        var laterSubscriberHeard = false;
        nav.LocationChanged += (_, _) => laterSubscriberHeard = true;

        await cut.InvokeAsync(() => nav.NavigateTo("/p/380000000000"));

        Assert.True(laterSubscriberHeard);
    }

    private CrossFeedSearch NewSearch(StubStore store)
    {
        var services = new ServiceCollection();
        services.AddScoped<IActiveFeedStore>(_ => store);
        return new CrossFeedSearch(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CrossFeedSearch>.Instance);
    }

    private void UseStore(StubStore store) => Services.AddScoped<IActiveFeedStore>(_ => store);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSearch()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FlowHeaderSearch>());
    }

    private static FeedGroup Group(string id, FeedRole role,
        Func<(DateTimeOffset, DateTimeOffset), IReadOnlyList<IEventFeedItem>>? rows = null, string labelKey = "Feed.GroupActual") =>
        new(id, labelKey, AllowsCreate: false, role, (from, to) => Task.FromResult(rows?.Invoke((from, to)) ?? []));

    private static TestRow Row(string title, DateTimeOffset at, string studio = "Studio", string? instructor = null) =>
        new(Guid.NewGuid(), title, at, studio, instructor);

    private sealed class StubStore(params FeedGroup[] groups) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) =>
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
            Task.FromResult<IReadOnlyList<FeedGroup>>(groups);
    }

    private sealed record TestRow(Guid Id, string Title, DateTimeOffset StartUtc, string StudioName, string? InstructorName) : IEventFeedItem
    {
        DateTimeOffset IEventFeedItem.EndUtc => StartUtc.AddHours(1);
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.Location => null;
        int IEventFeedItem.CapacityTotal => 0;
        int? IEventFeedItem.CapacityBooked => null;
        Guid? IEventFeedItem.BookingId => null;
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    }
}
