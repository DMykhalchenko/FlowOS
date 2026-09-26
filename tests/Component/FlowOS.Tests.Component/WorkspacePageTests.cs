using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5335 — the Workspace app-launcher grid renders one tile per FeedGroupPolicy cell the active
// facet resolves (the same source the Стрічка ring itself resolves from), plus Student's one
// genuinely-unsurfaced extra (Дисципліни). The other three "extra" candidates the original spec
// named (Абонемент/Мої записи/Моя історія) were dropped in review: they are dead-end redirects
// folded into /me/profile and /me/feed by #2903/#2912, not standalone pages.
public sealed class WorkspacePageTests : FlowOSTestContext
{
    [Fact]
    public void Student_RendersFeedTiles_PlusDisciplinesExtra()
    {
        var cut = Render(Student());

        // StudentRankOrder: Актуальне · Навчання · Обране · Досліджуйте (4, #5246 adds «Навчання») +
        // Дисципліни (1) = 5.
        var hrefs = TileHrefs(cut);
        Assert.Equal(5, hrefs.Count);
        Assert.Contains("/me/feed", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.EnrollmentsId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.FavoritesId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.DiscoverId}", hrefs);
        Assert.Contains("/me/settings?active=disciplines", hrefs);
    }

    [Fact]
    public void Teacher_RendersEveryTeacherRankOrderCell_AndNoDisciplinesExtra()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        // TeacherRankOrder: 19 cells (includes «Учні»/new-students restored by #4953, «Запити» appended
        // by #5655 — the requests this practitioner sent to studios — «Оренда залів» appended by #5953,
        // the halls studios have offered THEM — «Шляхи» inserted after «Сторінки» by #5243. #5246 had
        // also inserted «Навчання» here — a teacher is always also a student underneath — but #6136
        // removed it (and «Досліджуй») from the Teacher/Host tile sets, owner ruling: those two are
        // now student-facet-only).
        // #6267 folded «Види абонементів» into «Абонементи» as a sub-view (§6a-subview): 19 → 18, no tile.
        var hrefs = TileHrefs(cut);
        // #6269 folded «Заняття» into «Розклад» (§6a-subview): 18 → 17.
        // #6268 folded «Черга» into «Бронювання» (§6a-subview): 17 → 16.
        // #6299 made «Клієнти»/«Абонементи»/«Товари»/«Замовлення» Host-only (studio business): 16 → 12.
        Assert.Equal(12, hrefs.Count);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.MembershipPlansId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.WaitlistId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ClientsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.MembershipsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ProductsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.OrdersId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.NewStudentsId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.CollaborationRequestsId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.LeasedHallsId}", hrefs);
        Assert.DoesNotContain("/me/settings?active=disciplines", hrefs);
    }

    [Fact]
    public void Host_RendersEveryHostRankOrderCell_AndNoDisciplinesExtra()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var cut = Render(parameters);

        // HostRankOrder: 19 cells («Шляхи» inserted after «Сторінки» by #5243; #5246 had also inserted
        // «Навчання» here — a host is always also a student underneath — but #6136 removed it (and
        // «Досліджуй») from the Teacher/Host tile sets, owner ruling: those two are now
        // student-facet-only).
        // #6267 folded «Види абонементів» into «Абонементи» as a sub-view (§6a-subview): 19 → 18, no tile.
        var hrefs = TileHrefs(cut);
        // #6269 folded «Заняття» into «Розклад» (§6a-subview): 18 → 17.
        // #6268 folded «Черга» into «Бронювання» (§6a-subview): 17 → 16.
        Assert.Equal(16, hrefs.Count);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.MembershipPlansId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.WaitlistId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.MembershipsId}", hrefs);
        Assert.DoesNotContain("/me/settings?active=disciplines", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.EnrollmentsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.DiscoverId}", hrefs);
    }

    [Fact]
    public void ActualTile_LinksPlainFeedRoute_OtherTiles_CarryGroupQuery()
    {
        var cut = Render(Student());

        var hrefs = TileHrefs(cut);

        // Актуальне's own tile is the one exception: it links the bare feed route (the ring's own
        // default), never `?group=actual` — every other cell carries the fold-navigation query.
        Assert.Contains("/me/feed", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ActualId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.FavoritesId}", hrefs);
    }

    [Fact]
    public void Student_WithUpcomingClasses_RendersOneFlowCardEach()
    {
        var cut = Render(Student(Slot("Хатха"), Slot("Цигун")));

        var widget = cut.Find("section.ws-up");
        Assert.Equal(2, widget.QuerySelectorAll(".fc-card--clickable").Length);
        Assert.Empty(widget.QuerySelectorAll(".ws-up-empty"));
    }

    // #6351 — no drawn heading (the string survives only as the section's accessible name), and no row
    // renders as the «зараз» focus: every standalone row at Depth 0 used to draw the same lit line.
    [Fact]
    public void Student_Upcoming_DrawsNoHeading_AndNoRowAsTheFocus()
    {
        var cut = Render(Student(Slot("Хатха"), Slot("Цигун")));

        var widget = cut.Find("section.ws-up");
        Assert.False(string.IsNullOrWhiteSpace(widget.GetAttribute("aria-label")));
        Assert.Empty(widget.QuerySelectorAll("p:not(.ws-up-empty), h1, h2, h3"));
        Assert.Equal(2, widget.QuerySelectorAll(".fc-card").Length);
        Assert.Empty(widget.QuerySelectorAll(".fc-focus"));
    }

    [Fact]
    public void Student_WithNoUpcomingClasses_SaysSoInWords()
    {
        var cut = Render(Student());

        var widget = cut.Find("section.ws-up");
        Assert.Single(widget.QuerySelectorAll(".ws-up-empty"));
        Assert.Empty(widget.QuerySelectorAll(".fc-card--clickable"));
    }

    [Fact]
    public void Student_OpeningAnUpcomingClass_NavigatesToItsEventDetail()
    {
        var slot = Slot("Хатха");
        var cut = Render(Student(slot));

        cut.Find("section.ws-up .fc-card--clickable").Click();

        Assert.EndsWith($"/me/event/{slot.SlotId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #6264 — the owner's sketch: explicit rows read top-down, the consumer lenses last (next to the dock),
    // and no section header or hairline for any facet. Read from the rendered DOM, not from
    // FeedGroupPolicy.GridRowsFor alone — a page that ignored the policy would pass a policy test.
    [Fact]
    public void Host_Rows_FollowTheOwnersSketch()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var rows = RowIds(Render(parameters));

        Assert.Equal(3, rows.Count);
        Assert.Equal(
            [FeedGroupPolicy.StudioId, FeedGroupPolicy.PractitionersId, FeedGroupPolicy.ClientsId,
             FeedGroupPolicy.BookingsId],
            rows[0]);
        Assert.Equal(
            [FeedGroupPolicy.PaymentsId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.HostLeasesId, FeedGroupPolicy.ProductsId,
             FeedGroupPolicy.OrdersId, FeedGroupPolicy.NotificationsId, FeedGroupPolicy.ProUpgradeId],
            rows[1][..7]);
        Assert.Equal([FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ContentId], rows[2]);
    }

    // A cell the rows do not name (one still waiting for its fold) is appended to the second-to-last row,
    // never dropped — so every resolved cell stays one tap away until its fold lands.
    [Fact]
    public void Host_UnnamedCells_StayReachable_InTheSecondToLastRow()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var rows = RowIds(Render(parameters));

        // #6267 folded «Види абонементів» into «Абонементи» (§6a-subview): 19 → 18, and it is no cell at all
        // now. #6269 folded «Заняття» into «Розклад»: 18 → 17. #6268 folded «Черга» into «Бронювання»:
        // 17 → 16. «Навч. шляхи» is still an unnamed Host cell until #6270 moves it to Teacher only.
        Assert.Equal(16, rows.Sum(r => r.Length));
        Assert.DoesNotContain(rows, r => r.Contains(FeedGroupPolicy.MembershipPlansId));
        Assert.Contains(FeedGroupPolicy.LearningPathsId, rows[1]);
    }

    [Fact]
    public void Teacher_Rows_EndWithTheConsumerLenses()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var rows = RowIds(Render(parameters));

        Assert.Equal(FeedGroupPolicy.ScheduleId, rows[0][0]);
        Assert.Equal([FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ContentId], rows[^1]);
        // #6268 folded «Черга» into «Бронювання» (§6a-subview): 17 → 16.
        // #6299 made the four studio-business cells Host-only: 16 → 12.
        Assert.Equal(12, rows.Sum(r => r.Length));
        // «Досягнення» is named by no Teacher row, so GridRowsFor appends it here, never drops it (#6274).
        Assert.Equal(
            [FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.CollaborationRequestsId, FeedGroupPolicy.PaymentsId,
             FeedGroupPolicy.LeasedHallsId, FeedGroupPolicy.AchievementsId],
            rows[1]);
    }

    [Fact]
    public void Student_Rows_AreOneLine_InTheOwnersOrder()
    {
        var cut = Render(Student());
        var rows = RowIds(cut);

        // #6351 — Актуальне · Досліджуйте · Дисципліни · Навчання · Обране, on one line, «Актуальне»
        // bottom-left. The line fits a phone only on the Student track the shell class switches on.
        var row = Assert.Single(rows);
        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.DisciplinesTileId,
             FeedGroupPolicy.EnrollmentsId, FeedGroupPolicy.FavoritesId],
            row);
        Assert.Single(cut.FindAll("div.ws-shell.ws-shell--student"));
    }

    [Theory]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public void Grid_DrawsNoSectionHeaders(AppFacet facet)
    {
        var parameters = facet == AppFacet.Student
            ? Student()
            : TeacherOrHost(facet == AppFacet.Host
                ? FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host
                : FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        if (facet != AppFacet.Student)
            Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);

        var cut = Render(parameters);

        Assert.NotEmpty(cut.FindAll("div.ws-row a.ws-tile"));
        Assert.Empty(cut.FindAll(".ws-section-hdr"));
        // #6351 — the narrower phone track is the Student's alone; Teacher and Host keep 74px/8px.
        Assert.Equal(facet == AppFacet.Student, cut.FindAll(".ws-shell--student").Count == 1);
        Assert.Empty(cut.FindAll("[role=group]"));
    }

    // #6138 — badges reuse the map IActiveFeedStore.GetRingCountsAsync returns, the one the Стрічка ring
    // badges with (unread notifications per cell since #6257); a tile absent from that map carries no
    // badge.
    [Fact]
    public void CountedTile_RendersBadge_UncountedTileDoesNotEvenWhenPresent()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore(
            new Dictionary<string, int?> { [FeedGroupPolicy.BookingsId] = 3 }));
        Services.AddScoped<IWorkspaceUpcomingSource>(_ => new FixedUpcomingSource([]));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher),
        ], "test"));
        Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> parameters = p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        var bookingsTile = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.BookingsId}");
        Assert.NotNull(bookingsTile.QuerySelector(".ws-badge"));
        Assert.Equal("3", bookingsTile.QuerySelector(".ws-badge")!.TextContent);

        var spacesTile = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.SpacesId}");
        Assert.Null(spacesTile.QuerySelector(".ws-badge"));
    }

    // #6275 — epic #6263's before/after GA4 baseline: every tile carries the active facet and its
    // own tile id as data-track-click-* params, picked up by gtm-loader.js's click-delegation
    // trigger (fires on every open, unlike the once-per-element data-track-event).
    [Fact]
    public void Student_TileCarriesTrackingAttributes_WithTheActiveFacetAndTileId()
    {
        var cut = Render(Student());

        var favorites = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.FavoritesId}");

        Assert.Equal("workspace_tile_open", favorites.GetAttribute("data-track-click"));
        Assert.Equal("student", favorites.GetAttribute("data-track-click-facet"));
        Assert.Equal(FeedGroupPolicy.FavoritesId, favorites.GetAttribute("data-track-click-tile"));
    }

    [Fact]
    public void Host_TileTrackingAttributeCarries_HostAsTheFacet()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var cut = Render(parameters);

        var studio = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.StudioId}");
        Assert.Equal("host", studio.GetAttribute("data-track-click-facet"));
    }

    [Fact]
    public void Teacher_RendersNoUpcomingWidget()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        Assert.Empty(cut.FindAll("section.ws-up"));
    }

    private static readonly TimeSpan Liveness = TimeSpan.FromSeconds(30);

    // #5800 — the first LoadAsync (from OnParametersSetAsync) starts before the facet resolves
    // (Facets.Active is still null, so it reads isStudent = true) and is still awaiting
    // Upcoming.GetAsync when Facets.Changed fires a second LoadAsync that resolves Teacher and
    // completes without awaiting Upcoming at all. When the first run's delayed fetch finally
    // resolves, its continuation must not resurrect the Student widget on top of the now-current
    // Teacher grid.
    [Fact]
    public async Task FacetResolvesToTeacherWhileTheFirstLoadIsStillAwaitingUpcoming_DoesNotResurrectTheStudentWidget()
    {
        var gated = new GatedUpcomingSource();
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());
        Services.AddScoped<IWorkspaceUpcomingSource>(_ => gated);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher),
        ], "test"));

        // Facets.Active is still null at render time — the first LoadAsync reads isStudent = true
        // and blocks on gated.GetAsync before this constructor even returns.
        Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> parameters = p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
        var cut = Render(parameters);
        cut.WaitForAssertion(() => Assert.Equal(1, gated.CallCount), Liveness);

        // Release on the renderer's dispatcher: SetFacet's synchronous Changed event fires the
        // second LoadAsync via InvokeAsync, and the re-render it triggers must not race the
        // assertions below (same reasoning as AdminSettingsPageTests' gate release).
        await cut.InvokeAsync(() => Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher));

        // The second run resolves Teacher (isStudent = false) and — never touching
        // Upcoming.GetAsync — completes synchronously: still only the one call recorded above.
        // #6268 folded «Черга» into «Бронювання» (§6a-subview): 17 → 16.
        // #6299 made «Клієнти»/«Абонементи»/«Товари»/«Замовлення» Host-only: 16 → 12.
        cut.WaitForAssertion(() => Assert.Equal(12, TileHrefs(cut).Count), Liveness);
        Assert.Empty(cut.FindAll("section.ws-up"));
        Assert.Equal(1, gated.CallCount);

        // The stale first run's fetch finally resolves — its result must be discarded, not
        // applied on top of the current Teacher grid.
        await cut.InvokeAsync(() => gated.Complete([Slot("Хатха")]));

        Assert.Empty(cut.FindAll("section.ws-up"));
        Assert.Equal(12, TileHrefs(cut).Count);
    }

    private static DiscoverySlotFeedItemDto Slot(string title) => new(
        Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        "Студія", "studio", "Олена", 12,
        AccentElementSlug: "wood", InstructorElement: null, InstructorAvatarRef: null);

    // Each row's tile ids, read back from the rendered hrefs («Актуальне» links the bare feed route,
    // Дисципліни its settings tab, every other cell `?group=<id>`).
    private static List<string[]> RowIds(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        [.. cut.FindAll("div.ws-row").Select(row => row.QuerySelectorAll("a.ws-tile")
            .Select(a => a.GetAttribute("href") switch
            {
                "/me/feed" => FeedGroupPolicy.ActualId,
                "/me/settings?active=disciplines" => FeedGroupPolicy.DisciplinesTileId,
                var href => href!["/me/feed?group=".Length..],
            })
            .ToArray())];

    private static IReadOnlyList<string?> TileHrefs(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")).ToList();

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> Student(
        params IEventFeedItem[] upcoming)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());
        Services.AddScoped<IWorkspaceUpcomingSource>(_ => new FixedUpcomingSource(upcoming));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
    }

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> TeacherOrHost(string role)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());
        // Returns a class, so an absent widget on this facet is the page's decision, not an empty source.
        Services.AddScoped<IWorkspaceUpcomingSource>(_ => new FixedUpcomingSource([Slot("Хатха")]));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role),
        ], "test"));

        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
    }

    private sealed class FixedUpcomingSource(IReadOnlyList<IEventFeedItem> items) : IWorkspaceUpcomingSource
    {
        public Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, TenantId? viewerTenantId, CancellationToken cancellationToken) =>
            Task.FromResult(items);
    }

    // Does not complete until Complete() is called — lets a test hold a LoadAsync run open across
    // an await so a second, facet-driven run can land in between (#5800).
    private sealed class GatedUpcomingSource : IWorkspaceUpcomingSource
    {
        private readonly TaskCompletionSource<IReadOnlyList<IEventFeedItem>> _tcs = new();

        public int CallCount { get; private set; }

        public Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, TenantId? viewerTenantId, CancellationToken cancellationToken)
        {
            CallCount++;
            return _tcs.Task;
        }

        public void Complete(IReadOnlyList<IEventFeedItem> items) => _tcs.SetResult(items);
    }

    // Mirrors DefaultActiveFeedStore's ring resolution (FeedGroupPolicy.Resolve) without the
    // Pro-entitlement/EF machinery real store needs — exactly what this page's own logic reads.
    private sealed class PolicyBackedFeedStore(IReadOnlyDictionary<string, int?>? counts = null) : IActiveFeedStore
    {
        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            IReadOnlyList<FeedGroup> groups = [.. FeedGroupPolicy.Resolve(roles)
                .Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role, Empty, d.SectionId))];
            return Task.FromResult(groups);
        }

        public Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds) =>
            Task.FromResult(counts ?? new Dictionary<string, int?>());
    }
}
