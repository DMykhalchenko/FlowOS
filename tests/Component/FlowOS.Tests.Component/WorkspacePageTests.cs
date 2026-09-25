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
        var hrefs = TileHrefs(cut);
        Assert.Equal(19, hrefs.Count);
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
        var hrefs = TileHrefs(cut);
        Assert.Equal(19, hrefs.Count);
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
    public void Student_WithUpcomingClasses_RendersOneFlowCardEach_UnderTheEyebrow()
    {
        var cut = Render(Student(Slot("Хатха"), Slot("Цигун")));

        var widget = cut.Find("section.ws-up");
        Assert.Equal(2, widget.QuerySelectorAll(".fc-card--clickable").Length);
        Assert.Empty(widget.QuerySelectorAll(".ws-up-empty"));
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

    // #6138 — Teacher/Host cross GroupingThreshold (7 cells; 19 each here as of #6136), so the grid sections into
    // FeedGroupPolicy's own four (Money/People/Classes/Community), reusing the ring's own SectionId
    // rather than a page-local grouping.
    [Fact]
    public void Teacher_AboveGroupingThreshold_GroupsTilesIntoFourSections()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        var headers = cut.FindAll("span.ws-section-hdr").Select(h => h.TextContent).Distinct().ToList();
        Assert.Equal(4, headers.Count);
    }

    // Student never crosses GroupingThreshold (4 cells) — the grid stays one flat, unheaded run,
    // unchanged by #6138.
    [Fact]
    public void Student_BelowGroupingThreshold_RendersNoSectionHeaders()
    {
        var cut = Render(Student());

        Assert.Empty(cut.FindAll("span.ws-section-hdr"));
    }

    // #6138 — badges reuse IActiveFeedStore.GetRingCountsAsync's own fixed counted set, the same one
    // the Стрічка ring badges with; a tile outside that set never carries a badge, whatever count a
    // test double might otherwise be tempted to fabricate for it.
    [Fact]
    public void CountedTile_RendersBadge_UncountedTileDoesNotEvenWhenPresent()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore(
            new Dictionary<string, int?> { [FeedGroupPolicy.WaitlistId] = 3 }));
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

        var waitlistTile = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.WaitlistId}");
        Assert.NotNull(waitlistTile.QuerySelector(".ws-badge"));
        Assert.Equal("3", waitlistTile.QuerySelector(".ws-badge")!.TextContent);

        var clientsTile = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.ClientsId}");
        Assert.Null(clientsTile.QuerySelector(".ws-badge"));
    }

    // #6257 — the ring's section cell carries the SUM of its cells' counts; the workspace used to badge only
    // the tile, so «Оплати» had a number its section did not. The header now carries the same sum, and a
    // section with nothing counted carries none.
    [Fact]
    public void ASectionHeader_CarriesTheSumOfItsTilesCounts()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore(new Dictionary<string, int?>
        {
            [FeedGroupPolicy.PaymentsId] = 2,
            [FeedGroupPolicy.MembershipsId] = 1,
        }));
        Services.AddScoped<IWorkspaceUpcomingSource>(_ => new FixedUpcomingSource([]));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host),
        ], "test"));
        Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> parameters = p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var cut = Render(parameters);

        var sections = cut.FindAll("div.ws-section[role=group]");
        var money = sections.Single(sec => sec.QuerySelector($"a[href='/me/feed?group={FeedGroupPolicy.PaymentsId}']") is not null);
        Assert.Equal("3", money.QuerySelector(".ws-section-hdr .ws-section-count")!.TextContent);

        foreach (var other in sections.Where(sec => sec != money))
            Assert.Null(other.QuerySelector(".ws-section-count"));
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
        cut.WaitForAssertion(() => Assert.Equal(19, TileHrefs(cut).Count), Liveness);
        Assert.Empty(cut.FindAll("section.ws-up"));
        Assert.Equal(1, gated.CallCount);

        // The stale first run's fetch finally resolves — its result must be discarded, not
        // applied on top of the current Teacher grid.
        await cut.InvokeAsync(() => gated.Complete([Slot("Хатха")]));

        Assert.Empty(cut.FindAll("section.ws-up"));
        Assert.Equal(19, TileHrefs(cut).Count);
    }

    private static DiscoverySlotFeedItemDto Slot(string title) => new(
        Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        "Студія", "studio", "Олена", 12,
        AccentElementSlug: "wood", InstructorElement: null, InstructorAvatarRef: null);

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
