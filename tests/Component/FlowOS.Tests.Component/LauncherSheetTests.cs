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
using Xunit;

namespace FlowOS.Tests.Component;

// #6368 — the launcher sheet (the /me/workspace page until then) carries the grid unchanged.
// #5335 — the Workspace app-launcher grid renders one tile per FeedGroupPolicy cell the active
// facet resolves (the same source the Стрічка ring itself resolves from), plus Student's one
// genuinely-unsurfaced extra (Дисципліни). The other three "extra" candidates the original spec
// named (Абонемент/Мої записи/Моя історія) were dropped in review: they are dead-end redirects
// folded into /me/account and /me/feed by #2903/#2912, not standalone pages.
public sealed class LauncherSheetTests : FlowOSTestContext
{
    // #8021 — the swipe module only adds a gesture. A failed import (a versioned asset gone after a deploy, a network error) used to escape
    // OnAfterRenderAsync, tear the circuit down and raise a prod S2 alert; now the sheet renders and works without it.
    [Fact]
    public async Task AFailedImportOfTheSwipeModule_DoesNotBreakTheSheet()
    {
        // bUnit refuses to script a failing import through Setup<IJSObjectReference>, so the browser is wrapped: everything goes to bUnit's runtime except
        // the one import that "fails to load".
        var inner = JSInterop.JSRuntime;
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new ImportOfSwipeModuleFails(inner));

        var cut = Render(Student());
        await Task.Delay(100);

        Assert.NotEmpty(TileHrefs(cut));
    }

    [Fact]
    public void Student_RendersFeedTiles_WithoutThePublicPractitionersLink()
    {
        var cut = Render(Student());

        // StudentRankOrder: Актуальне · Навчання · Обране (3; «Досліджуйте» left with #8449), less
        // «Обране», which #6368 keeps as a ring cell only, and less «Актуальне», which #6944 made a dock key
        // = 1. #7202 took the «Викладачі» → /practitioners tile (#6696) out; with «Профіль» and
        // «Зворотній звʼязок» the sheet is three tiles.
        var hrefs = TileHrefs(cut);
        Assert.Single(hrefs);
        Assert.DoesNotContain("/me/feed", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.EnrollmentsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.FavoritesId}", hrefs);
        Assert.DoesNotContain("/me/feed?group=discover", hrefs); // #8449 — the group is gone
        Assert.DoesNotContain("/practitioners", hrefs);
        Assert.DoesNotContain("/me/settings?active=disciplines", hrefs);
    }

    [Fact]
    public void Teacher_RendersEveryTeacherRankOrderCell_AndNoPublicPractitionersExtra()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        // TeacherRankOrder: 19 cells (includes «Учні»/new-students restored by #4953, «Запити» appended
        // by #5655 — the requests this practitioner sent to studios — «Оренда приміщень» appended by #5953,
        // the halls studios have offered THEM — «Шляхи» inserted after «Сторінки» by #5243. #5246 had
        // also inserted «Навчання» here — a teacher is always also a student underneath — but #6136
        // removed it (and «Досліджуй») from the Teacher/Host tile sets, owner ruling: those two are
        // now student-facet-only).
        // #6267 folded «Види абонементів» into «Абонементи» as a sub-view (§6a-subview): 19 → 18, no tile.
        var hrefs = TileHrefs(cut);
        // #6269 folded «Заняття» into «Розклад» (§6a-subview): 18 → 17.
        // #6268 folded «Черга» into «Бронювання» (§6a-subview): 17 → 16.
        // #6299 made «Клієнти»/«Абонементи»/«Товари»/«Замовлення» Host-only (studio business): 16 → 12.
        // #6295 folded «Простори» into «Розклад» as a sub-view (§6a-subview): 12 → 11.
        // #6296 merged «Запити»/«Оренда приміщень» into one «Студії» tile (§6a-subview): 11 → 10.
        // «Обране» left the Teacher grid (owner, 2026-09-30): 10 → 9.
        // #6954 moved the «Сторінки» and «Навчальні плани» catalogues out of the feed into settings: 7 → 5.
        Assert.Equal(5, hrefs.Count);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ContentId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.LearningPathsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.MembershipPlansId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.WaitlistId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ClientsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.MembershipsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ProductsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.OrdersId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.SpacesId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.NewStudentsId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.StudioRelationsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.CollaborationRequestsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.LeasedHallsId}", hrefs);
        Assert.DoesNotContain("/practitioners", hrefs);
    }

    [Fact]
    public void Host_RendersEveryHostRankOrderCell_AndNoPublicPractitionersExtra()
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
        // #6490 retired «pro-upgrade» as a ring cell entirely (moved to FlowAccountMenu): 16 → 15.
        // «Обране» left the Host grid (owner, 2026-09-30): 15 → 14.
        // #6956 retired «Товари» (shop catalogue → the `shop` settings category): 12 → 11 rendered tiles.
        // #6954 moved «Сторінки» and «Навчальні плани» into settings: 11 → 9.
        // #8500 retired «Повідомлення» as a feed cell (owner ruling 25.10): 9 → 8.
        // #8329 retired «Бронювання»/«Черга» from the Host's ring (21c §2.2): 8 → 7.
        Assert.Equal(7, hrefs.Count);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ContentId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.LearningPathsId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.MembershipPlansId}", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.WaitlistId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.MembershipsId}", hrefs);
        Assert.DoesNotContain("/practitioners", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.EnrollmentsId}", hrefs);
        Assert.DoesNotContain("/me/feed?group=discover", hrefs);
    }

    // #6944 — «Актуальне» is a dock key, not a tile: no sheet carries the bare feed route or `?group=actual`
    // for any facet, and every remaining feed cell carries the fold-navigation query.
    [Theory]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public void ActualTile_IsNotInTheSheet_ForAnyFacet(AppFacet facet)
    {
        var parameters = facet == AppFacet.Student
            ? Student()
            : TeacherOrHost(facet == AppFacet.Host
                ? FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host
                : FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        if (facet != AppFacet.Student)
            Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);

        var hrefs = TileHrefs(Render(parameters));

        Assert.NotEmpty(hrefs);
        Assert.DoesNotContain("/me/feed", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ActualId}", hrefs);
    }

    // #6490 / #6518 — the business cells are one flat, packed row, not one row per owner-sketch cluster
    // and not a fixed-row-count balanced split either (PR #6514's PackBalanced, reverted by #6518 for
    // stopping short of the grid's actual column capacity — a 6-tile Teacher set became 3+3 instead of
    // 4+2). The two owner-sketch clusters concatenate into one row; the fixed last row (the consumer
    // lenses) is unchanged. Read from the rendered DOM, not from FeedGroupPolicy.GridRowsFor alone — a
    // page that ignored the policy would pass a policy test.
    [Fact]
    public void Host_Rows_FollowTheOwnersSketch()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var rows = RowIds(Render(parameters));

        // #6944 — one flat row: the business cells, then the consumer lenses trailing them.
        var row = Assert.Single(rows);
        // #6490 retired «pro-upgrade» as a ring cell entirely (moved to FlowAccountMenu): 11 named -> 10.
        // #6956 retired «Товари» (shop catalogue → the `shop` settings category): 10 named -> 9.
        Assert.Equal(
            [FeedGroupPolicy.StudioId, FeedGroupPolicy.PractitionersId, FeedGroupPolicy.ClientsId,
             FeedGroupPolicy.PaymentsId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.HostLeasesId,
             FeedGroupPolicy.OrdersId],
            row);
        // #6954 moved «Сторінки» and «Навчальні плани» into settings: they close the flow no longer.
        Assert.DoesNotContain(FeedGroupPolicy.ContentId, row);
        Assert.DoesNotContain(FeedGroupPolicy.LearningPathsId, row);
    }

    // A cell the row order does not name (one still waiting for its fold) is appended to the END of the
    // business row, never dropped — so every resolved cell stays one tap away until its fold lands.
    [Fact]
    public void Host_UnnamedCells_StayReachable_InTheBusinessRow()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var rows = RowIds(Render(parameters));

        // #6267 folded «Види абонементів» into «Абонементи» (§6a-subview): 19 → 18, and it is no cell at all
        // now. #6269 folded «Заняття» into «Розклад»: 18 → 17. #6268 folded «Черга» into «Бронювання»:
        // 17 → 16. #6490 retired «pro-upgrade» as a ring cell entirely: 16 → 15.
        // Then «Обране» left the Host launcher grid (owner, 2026-09-30): 15 → 14.
        // #6956 retired «Товари» (shop catalogue → the `shop` settings category): 12 → 11.
        // #6954 moved «Сторінки» and «Навчальні плани» into settings: 11 → 9.
        // #8500 retired «Повідомлення» as a feed cell (owner ruling 25.10): 9 → 8.
        // #8329 retired «Бронювання»/«Черга» from the Host's ring (21c §2.2): 8 → 7.
        Assert.Equal(7, rows.Sum(r => r.Length));
        Assert.DoesNotContain(rows, r => r.Contains(FeedGroupPolicy.MembershipPlansId));
        var row = Assert.Single(rows);
        Assert.DoesNotContain(FeedGroupPolicy.ContentId, row);
        Assert.DoesNotContain(FeedGroupPolicy.LearningPathsId, row);
    }

    [Fact]
    public void Teacher_Rows_EndWithTheConsumerLenses()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var rows = RowIds(Render(parameters));

        var row = Assert.Single(rows);
        Assert.Equal(FeedGroupPolicy.ScheduleId, row[0]);
        // #6954 moved «Сторінки» and «Навчальні плани» (#6616) into settings: «Платежі» closes the row now.
        Assert.Equal(FeedGroupPolicy.PaymentsId, row[^1]);
        Assert.DoesNotContain(FeedGroupPolicy.ContentId, row);
        Assert.DoesNotContain(FeedGroupPolicy.LearningPathsId, row);
        // #6268 folded «Черга» into «Бронювання» (§6a-subview): 17 → 16.
        // #6299 made the four studio-business cells Host-only: 16 → 12.
        // #6295 folded «Простори» into «Розклад» as a sub-view: 12 → 11.
        // #6296 merged «Запити»/«Оренда приміщень» into one «Студії» tile: 11 → 10.
        // «Обране» left the grid (owner, 2026-09-30): 10 → 9.
        Assert.Equal(5, rows.Sum(r => r.Length));
        Assert.Equal(
            [FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId,
             FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.StudioRelationsId],
            row[..4]);
        Assert.DoesNotContain(FeedGroupPolicy.AchievementsId, row);
    }
    [Fact]
    public void Student_Tiles_AreOneSequence_InTheOwnersOrder()
    {
        var cut = Render(Student());
        var rows = RowIds(cut);

        // #6351 — ONE sequence in the owner's order; #6368 took «Обране» out (owner: a lone tile on a
        // phone's second line), so the four tiles are one line at every width.
        var row = Assert.Single(rows);
        Assert.Equal(
            [FeedGroupPolicy.EnrollmentsId],
            row);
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

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher),
        ], "test"));
        Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> parameters = p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<LauncherSheet>();
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        var bookingsTile = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.BookingsId}");
        Assert.NotNull(bookingsTile.QuerySelector(".ws-badge"));
        Assert.Equal("3", bookingsTile.QuerySelector(".ws-badge")!.TextContent);

        // #6295 folded «Простори» into «Розклад» as a sub-view, so it is no longer a launcher tile of its
        // own, and #6954 moved «Навч. плани» into settings — «Нові учні» (absent from the counts map above) is the
        // uncounted control now.
        var newStudentsTile = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.NewStudentsId}");
        Assert.Null(newStudentsTile.QuerySelector(".ws-badge"));
    }

    // #6275 — epic #6263's before/after GA4 baseline: every tile carries the active facet and its
    // own tile id as data-track-click-* params, picked up by gtm-loader.js's click-delegation
    // trigger (fires on every open, unlike the once-per-element data-track-event).
    [Fact]
    public void Student_TileCarriesTrackingAttributes_WithTheActiveFacetAndTileId()
    {
        var cut = Render(Student());

        // «Навчання», not «Обране»: #6368 keeps «Обране» out of the Student sheet.
        var discover = cut.FindAll("a.ws-tile")
            .Single(a => a.GetAttribute("href") == $"/me/feed?group={FeedGroupPolicy.EnrollmentsId}");

        Assert.Equal("workspace_tile_open", discover.GetAttribute("data-track-click"));
        Assert.Equal("student", discover.GetAttribute("data-track-click-facet"));
        Assert.Equal(FeedGroupPolicy.EnrollmentsId, discover.GetAttribute("data-track-click-tile"));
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

    // #6368 — icons only (owner, 2026-09-27: «В шторке только иконки», «Без ближайших занятий»): the
    // Student upcoming widget the page carried (#5605/#6351) is not in the sheet, for any facet.
    [Fact]
    public void Student_Sheet_CarriesOnlyTheTiles_NoUpcomingClasses()
    {
        var cut = Render(Student());

        Assert.Single(TileHrefs(cut));
        Assert.Equal(3, cut.FindAll("a.ws-tile").Count);
        Assert.Empty(cut.FindAll("section.ws-up"));
        Assert.Empty(cut.FindAll(".fc-card"));
    }

    private static readonly TimeSpan Liveness = TimeSpan.FromSeconds(30);

    // #5800 — the first LoadAsync (from OnParametersSetAsync) starts before the facet resolves
    // (Facets.Active is still null, so it asks for the consumer/Student cells) and is still awaiting the
    // feed store when Facets.Changed fires a second LoadAsync that resolves Teacher. When the first run's
    // delayed read finally resolves, its continuation must not put the Student tiles back over the
    // now-current Teacher grid. (The bug was found on the Student upcoming widget, which #6368 removed;
    // the generation guard it added protects the grid the same way.)
    [Fact]
    public async Task FacetResolvesToTeacherWhileTheFirstLoadIsStillAwaitingTheStore_DoesNotResurrectTheStudentTiles()
    {
        var gated = new FirstCallGatedFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => gated);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher),
        ], "test"));

        Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> parameters = p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<LauncherSheet>();
        var cut = Render(parameters);
        cut.WaitForAssertion(() => Assert.Equal(1, gated.CallCount), Liveness);

        // Release on the renderer's dispatcher: SetFacet's synchronous Changed event fires the
        // second LoadAsync via InvokeAsync, and the re-render it triggers must not race the
        // assertions below (same reasoning as AdminSettingsPageTests' gate release).
        await cut.InvokeAsync(() => Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher));

        // #6299 made «Клієнти»/«Абонементи»/«Товари»/«Замовлення» Host-only, then #6295 folded «Простори»
        // into «Розклад» as a sub-view, then #6296 merged «Запити»/«Оренда приміщень» into «Студії»:
        // Teacher has 9 (10 before «Обране» left the grid, 2026-09-30), then 5 once #6954 moved the
        // «Сторінки» and «Навчальні плани» catalogues into settings.
        cut.WaitForAssertion(() => Assert.Equal(5, TileHrefs(cut).Count), Liveness);
        Assert.Equal(2, gated.CallCount);

        // The stale first run's read finally resolves with the Student cells — discarded.
        await cut.InvokeAsync(gated.ReleaseFirst);

        Assert.Equal(5, TileHrefs(cut).Count);
        Assert.DoesNotContain("/practitioners", TileHrefs(cut));
    }

    // #6368 / #6107 — reopening the sheet marks the tile of the page underneath as current (owner: «Да,
    // при повторном открытии шторки»). Nothing else is marked. #6944: «Актуальне» is a dock key now, so
    // over the bare feed no tile is current; over another feed cell, that cell's tile is.
    [Fact]
    public void OverAFeedCell_ThatCellsTile_IsCurrent_AndNoOther()
    {
        var parameters = Student();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"me/feed?group={FeedGroupPolicy.EnrollmentsId}");

        var cut = Render(parameters);

        var current = cut.FindAll("a.ws-tile[aria-current=page]");
        Assert.Equal($"/me/feed?group={FeedGroupPolicy.EnrollmentsId}", Assert.Single(current).GetAttribute("href"));
        Assert.Contains("is-current", current[0].GetAttribute("class") ?? string.Empty);
    }

    [Fact]
    public void OverTheBareFeed_NoTileIsCurrent_BecauseActualIsADockKey()
    {
        var parameters = Student();
        Services.GetRequiredService<NavigationManager>().NavigateTo("me/feed");

        var cut = Render(parameters);

        Assert.NotEmpty(TileHrefs(cut));
        Assert.Empty(cut.FindAll("a.ws-tile[aria-current]"));
    }

    [Fact]
    public void OverAPageNoTileOpens_NoTileIsCurrent()
    {
        var parameters = Student();
        Services.GetRequiredService<NavigationManager>().NavigateTo("calendar");

        var cut = Render(parameters);

        Assert.NotEmpty(TileHrefs(cut));
        Assert.Empty(cut.FindAll("a.ws-tile[aria-current]"));
    }

    [Theory]
    [InlineData("/me/feed", "me/feed", true)]
    [InlineData("/me/feed", "me/feed?group=actual", true)]
    [InlineData("/me/feed", "me/feed?group=favorites", false)]
    [InlineData("/me/feed?group=favorites", "me/feed?group=favorites", true)]
    // A sub-view is still its parent cell (component-canon §6a-subview).
    [InlineData("/me/feed?group=bookings", "me/feed?group=bookings&view=waitlist", true)]
    [InlineData("/me/feed?group=bookings", "me/feed", false)]
    [InlineData("/me/settings?active=disciplines", "me/settings?active=disciplines", true)]
    [InlineData("/me/settings?active=disciplines", "me/settings", false)]
    [InlineData("/me/feed", "me/feedback", false)]
    [InlineData("/me/feed", "calendar", false)]
    public void IsCurrent_MatchesPathAndTheDestinationPickingKeysOnly(string tileHref, string page, bool expected)
        => Assert.Equal(expected, LauncherSheet.IsCurrent(tileHref, page));

    // #7053 — «Профіль» and «Зворотній звʼязок» left the header account menu for the sheet: the last two tiles
    // of the one flat flow, for every facet. The profile follows the ACTIVE facet (the dock key it replaced
    // did too, #1928), so it always agrees with the role badge in the header.
    [Theory]
    [InlineData(AppFacet.Student, "/me/account")]
    [InlineData(AppFacet.Teacher, "/practitioner/profile")]
    [InlineData(AppFacet.Host, "/practitioner/profile")]
    public void AccountTiles_AreTheLastTwo_ProfileFollowsTheActiveFacet(AppFacet facet, string profileHref)
    {
        var parameters = facet == AppFacet.Student
            ? Student()
            : TeacherOrHost(facet == AppFacet.Host
                ? FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host
                : FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);

        var cut = Render(parameters);

        var all = cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal([profileHref, LauncherAccountTiles.FeedbackHref], all[^2..]);
        Assert.Single(cut.FindAll("div.ws-row"));
    }

    [Fact]
    public void AccountTiles_AreOrdinaryTiles_WithNoBadge_AndTheirOwnTrackingId()
    {
        var cut = Render(Student());

        var profile = cut.FindAll("a.ws-tile").Single(a => a.GetAttribute("href") == "/me/account");
        var feedback = cut.FindAll("a.ws-tile").Single(a => a.GetAttribute("href") == "/me/feedback");

        Assert.Equal("profile", profile.GetAttribute("data-track-click-tile"));
        Assert.Equal("feedback", feedback.GetAttribute("data-track-click-tile"));
        Assert.Empty(profile.QuerySelectorAll(".ws-badge"));
        Assert.Empty(feedback.QuerySelectorAll(".ws-badge"));
        Assert.Contains("Profile", profile.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void OverTheAccountScreen_TheProfileTile_IsCurrent()
    {
        var parameters = Student();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/account");

        var cut = Render(parameters);

        var current = cut.FindAll("a.ws-tile[aria-current=page]");
        Assert.Equal("/me/account", Assert.Single(current).GetAttribute("href"));
    }

    // #8008 — dark in production: with Release.Leasing.FindHall off (the default) the tile is absent even for a practitioner with a profile.
    [Fact]
    public void FindHallTile_FlagOff_IsAbsentEvenWithAProfile()
    {
        GivenPractitionerProfile(has: true);
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        Assert.DoesNotContain(LauncherAccountTiles.FindHallHref, cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")));
    }

    // #8033 — «Знайти зал» follows the practitioner PROFILE, not the active Teacher role (owner, #7361 2026-10-18): with the flag on and a profile it is there
    // whatever facet is active, and it still sits right before the two account tiles.
    [Theory]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    [InlineData(AppFacet.Student)]
    public void FindHallTile_WithTheFlagOnAndAProfile_IsPresent_WhateverTheFacet(AppFacet facet)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall));
        GivenPractitionerProfile(has: true);
        var parameters = facet == AppFacet.Student
            ? Student()
            : TeacherOrHost(facet == AppFacet.Host
                ? FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host
                : FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);

        var cut = Render(parameters);

        var all = cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains(LauncherAccountTiles.FindHallHref, all);
        Assert.Equal(LauncherAccountTiles.FindHallHref, all[^3]);
        var tile = cut.Find($"a.ws-tile[href='{LauncherAccountTiles.FindHallHref}']");
        Assert.Equal(LauncherAccountTiles.FindHallId, tile.GetAttribute("data-track-click-tile"));
        Assert.Equal("workspace_tile_open", tile.GetAttribute("data-track-click"));
    }

    // The gate is the profile, not the role: a teacher-facet account with no practitioner profile does NOT get the tile.
    [Fact]
    public void FindHallTile_WithNoProfile_IsAbsentEvenForATeacherFacet()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall));
        GivenPractitionerProfile(has: false);
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        Assert.DoesNotContain(LauncherAccountTiles.FindHallHref, cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")));
    }

    // ── Release.Shell.MenuBoard (owner 2026-10-22, board Menu): the sections by what the person HAS ──────────────────────────────────────────────────────────────────────────────────────────────────

    private void MenuBoardOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));

    private void GivenSpaceNamed(string name, string? logoRef = null)
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Admin.IStudioSettingsClient>();
        NSubstitute.SubstituteExtensions.Returns(
            client.GetAsync(NSubstitute.Arg.Any<TenantId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult<FlowOS.Web.Admin.StudioSettingsDto?>(new FlowOS.Web.Admin.StudioSettingsDto(name, null, null, null, null, "Europe/Kyiv", false, false, LogoRef: logoRef)));
        Services.AddSingleton(client);
    }

    [Fact]
    public void MenuBoardOff_TheGridOfTilesIsUnchanged_AndNoBoardIsDrawn()
    {
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll("a.ws-tile"));
        Assert.Empty(cut.FindAll(".dp"));
    }

    // ── D52-N12 / #8861 layer 3 — one markup for the panel and the phone's sheet ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void MenuBoard_TheSheetHasAGrabHandle_ForTheSwipeOnAPhone()
    {
        MenuBoardOn();
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll(".dp"));                                   // the positive half: the sheet is the board's
        Assert.NotEmpty(cut.FindAll("section.ls-sheet--menu > .ls-grab"));
    }

    [Fact]
    public void MenuBoard_ATeacherWithAProfile_SeesTeachingKeys_AndTheirOwnPlan_AndAQuietCreateRowUnderThem()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        var cut = Render(PersonIn(null, PersonSurface("Марія")));   // no tenant: a teacher with no space of their own

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        var hrefs = cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-key").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal(["/practitioner/students", "/practitioner/payments", "/settings?active=teacher-bookings", "/settings?active=teach-disciplines"], hrefs);
        Assert.Equal("/onboarding/host", cut.Find("section[aria-labelledby='dp-h-teaching'] a.dp-create").GetAttribute("href"));
        Assert.Empty(cut.FindAll("a.dp-start"));                              // «Почати» disappears when the person teaches
    }

    [Fact]
    public void MenuBoard_AStudentWithoutAProfile_HasNoTeachingGroup()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: false);
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll("a.dp-start"));                           // the positive half
        Assert.Empty(cut.FindAll("#dp-h-teaching"));
    }

    // #8521 — the space is the person's, not the hat's: an owner wearing another hat still has the space group and its buttons.
    [Theory]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Student)]
    public void MenuBoard_ASpaceOwnerWearingAnotherHat_StillSeesTheSpaceGroup(AppFacet facet)
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(facet);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".dp-space-mark").GetAttribute("aria-label")));
        Assert.Equal("owner", cut.Find(".dp-space-role").TextContent.Trim());
        Assert.Contains("/me/feed?group=payments", cut.FindAll(".dp-space .dp-key").Select(a => a.GetAttribute("href")));
        Assert.Empty(cut.FindAll("a.dp-start"));
    }

    // The boards (#9134): «Розклад · Оплати · Викладачі · Приміщення» are shown, and the count of «Оплати» is the one rose number (an action, not a total).
    [Fact]
    public void MenuBoard_TheSpaceButtons_AreInTheBoardsOrder_AndThePaymentsOneCarriesItsCount()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);   // registers its own store — the counted one goes AFTER it, the last registration wins
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore(new Dictionary<string, int?> { [FeedGroupPolicy.PaymentsId] = 2 }));
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dp-badge")));
        Assert.Equal("2", cut.Find(".dp-badge").TextContent.Trim());
        Assert.Equal(["/me/feed?group=studio&view=all", "/me/feed?group=payments", "/settings?active=facilitators", "/settings?active=rooms"],
            cut.FindAll(".dp-space .dp-key").Select(a => a.GetAttribute("href")!).ToArray());
    }

    // #9134 — the role groups of Settings moved into the blocks: four buttons shown, the rest under «Показати все», one block open at a time, no «Налаштування» link left in a space's head.
    [Fact]
    public void MenuBoard_ASpace_ShowsFourButtons_AndTheRestOpenUnderTheAccordion_WhileTheOtherBlocksFold()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".dp-space .dp-key").Count));
        Assert.Empty(cut.FindAll(".dp-space-set"));                                                       // the «Налаштування» link is gone
        var toggle = cut.Find(".dp-space .dp-more");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));

        toggle.Click();

        var hrefs = cut.FindAll(".dp-space .dp-key").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal("true", cut.Find(".dp-space .dp-more").GetAttribute("aria-expanded"));
        Assert.Contains("/me/feed?group=clients", hrefs);                                                  // #9300: «Учні» of the space, after «Приміщення»
        Assert.Contains("/settings?active=space-profile", hrefs);
        Assert.Contains("/settings?active=space-disciplines", hrefs);
        Assert.Contains("/settings?active=space-bookings", hrefs);
        Assert.Contains("/settings?active=shop", hrefs);
        Assert.Contains("/settings?active=space-pages", hrefs);
        Assert.Contains("/settings?active=space-learning-paths", hrefs);
        Assert.Contains("/settings?active=integrations", hrefs);
        Assert.Contains("/settings?active=space-notification-defaults", hrefs);
        Assert.Contains("/settings?active=space-subscription", hrefs);
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-key"));                   // the other blocks fold to their heading line

        cut.Find(".dp-space .dp-more").Click();

        Assert.Equal(4, cut.FindAll(".dp-space .dp-key").Count);                                          // closing it brings every block back
        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-key"));
    }

    [Fact]
    public void MenuBoard_ATeacherWithoutASpace_OpensTheRestOfTheirGroupUnderTheAccordion()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-more")));
        cut.Find("section[aria-labelledby='dp-h-teaching'] .dp-more").Click();

        var hrefs = cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-key").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal(["/practitioner/students", "/practitioner/payments", "/settings?active=teacher-bookings", "/settings?active=teach-disciplines", "/settings?active=pages",
            "/settings?active=learning-paths", "/settings?active=google-calendar", "/settings?active=public-feed", "/settings?active=teacher-notifications", "/settings?active=teacher-subscription"], hrefs);
    }

    [Fact]
    public void MenuBoard_ABlockWithFourButtonsOrFewer_HasNoAccordion()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-key")));
        Assert.All(cut.FindAll(".dp-more"), toggle => Assert.Equal("false", toggle.GetAttribute("aria-expanded")));
    }

    // #9147 — the head of a space block is the space's mark, not its name: the logo when the space has one, the monogram when it has not; the name is the mark's title and label.
    [Fact]
    public void MenuBoard_ASpaceWithoutALogo_ShowsItsMonogram_AndNoNameText()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-space-mark")));
        var mark = cut.Find(".dp-space-mark");
        Assert.Equal("ПД", mark.TextContent.Trim());
        Assert.Empty(mark.QuerySelectorAll("img"));
        Assert.Equal("Простір Дихання", mark.GetAttribute("title"));
        Assert.DoesNotContain("Простір Дихання", cut.Find(".dp-space-head").TextContent);          // the name is not drawn as text any more
    }

    [Fact]
    public void MenuBoard_ASpaceWithALogo_ShowsTheImage_NotTheMonogram()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання", logoRef: "logos/pd.png");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-space-mark img.dp-space-logo")));
        Assert.Equal("/media/logos/pd.png", cut.Find(".dp-space-mark img.dp-space-logo").GetAttribute("src"));
        Assert.DoesNotContain("ПД", cut.Find(".dp-space-mark").TextContent);                        // the positive half is the image above; the monogram is its fallback only
        Assert.Equal("Простір Дихання", cut.Find(".dp-space-mark").GetAttribute("aria-label"));
    }

    [Fact]
    public void MenuBoard_Learning_HasNoCountOnItsButtons()
    {
        MenuBoardOn();
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-key"));   // the positive half
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-badge"));
    }

    // «Шукати в усьому» (board DeskMenu, owner 2026-10-22): the field leads to the cross-feed search — cells that match while typing, the rows across every cell on Enter / the «search everywhere» row.
    [Fact]
    public void MenuSearch_Typing_OffersTheMatchingCell_AndOpeningItNavigatesToThatCell()
    {
        MenuBoardOn();
        var cut = Render(Student());
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();
        var learning = localizer["Feed.GroupEnrollments"].Value;

        cut.Find(".ms-in").Input(learning[..3]);

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".ms-row:not(.ms-run) .ms-nm"), n => n.TextContent == learning));
        cut.FindAll(".ms-row:not(.ms-run)").First(r => r.QuerySelector(".ms-nm")!.TextContent == learning).Click();

        Assert.EndsWith("/me/feed?group=enrollments", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void MenuSearch_RunAll_ShowsItsAnswer_NotAnEndlessSearching()
    {
        MenuBoardOn();
        var cut = Render(Student());

        cut.Find(".ms-in").Input("zzzz-no-such-thing");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ms-run")));
        cut.Find(".ms-run").Click();

        // The positive half: the panel moved on from the suggestions to a verdict — here, no hit anywhere.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ms-note")));
        Assert.Contains("zzzz-no-such-thing", cut.Find(".ms-note").TextContent);
    }

    // The launcher reads «has a practitioner profile» through IPractitionerClient; the gate uses only whether it is null.
    private void GivenPractitionerProfile(bool has, int disciplines = 0)
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>();
        var profile = has
            ? new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Марія", "mariia", "Active", [.. Enumerable.Range(1, disciplines).Select(i => new FlowOS.Modules.Practitioner.Application.Queries.DisciplineDto($"D{i}", "c", "e"))], [], null, null, DateTimeOffset.UtcNow)
            : null;
        NSubstitute.SubstituteExtensions.Returns(
            client.GetOwnProfileAsync(NSubstitute.Arg.Any<PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(profile));
        Services.AddSingleton(client);
    }

    // Each row's tile ids, read back from the rendered hrefs (every cell is `?group=<id>`).
    private static List<string[]> RowIds(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        [.. cut.FindAll("div.ws-row").Select(row => row.QuerySelectorAll("a.ws-tile")
            .Where(a => !IsAccountTile(a.GetAttribute("href")))
            .Select(a => a.GetAttribute("href")!["/me/feed?group=".Length..])
            .ToArray())];

    private static IReadOnlyList<string?> TileHrefs(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")).Where(h => !IsAccountTile(h)).ToList();

    // #7053 — «Профіль» and «Зворотній звʼязок» are not feed cells: the feed-cell assertions above read around
    // them, and the tests below read only them. #7361 — «Знайти зал» is the same kind of tile (appended by the
    // sheet, never a ring cell), so the feed-cell counts read around it too; its own tests are below.
    private static bool IsAccountTile(string? href) =>
        href is "/me/account" or "/practitioner/profile" or LauncherAccountTiles.FeedbackHref or LauncherAccountTiles.FindHallHref;

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> Student()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<LauncherSheet>();
    }

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> TeacherOrHost(string role)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role),
        ], "test"));

        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<LauncherSheet>();
    }

    // The first GetGroupsAsync call does not complete until ReleaseFirst() — it then answers with the
    // cells for the roles it was asked about — so a test can hold a LoadAsync run open across an await
    // while a second, facet-driven run lands in between (#5800). Every later call answers at once.
    private sealed class FirstCallGatedFeedStore : IActiveFeedStore
    {
        private readonly PolicyBackedFeedStore _inner = new();
        private readonly TaskCompletionSource _gate = new();

        public int CallCount { get; private set; }

        public void ReleaseFirst() => _gate.SetResult();

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) =>
            _inner.GetLoader(actorId);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
            _inner.GetAggregateLoader(actorId, tenantId, roles);

        public async Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            if (++CallCount == 1)
                await _gate.Task;
            return await _inner.GetGroupsAsync(actorId, tenantId, roles);
        }

        public Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds) =>
            _inner.GetRingCountsAsync(actorId, tenantId, groupIds);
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
                .Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role, Empty))];
            return Task.FromResult(groups);
        }

        public Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds) =>
            Task.FromResult(counts ?? new Dictionary<string, int?>());
    }

    private sealed class ImportOfSwipeModuleFails(Microsoft.JSInterop.IJSRuntime inner) : Microsoft.JSInterop.IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => identifier == "import" && args is [string module, ..] && module.Contains("sheet-swipe.js")
                ? throw new Microsoft.JSInterop.JSException("Importing a module script failed.")
                : inner.InvokeAsync<TValue>(identifier, cancellationToken, args);
    }

    // ── D52-N12 / #8861 layer 2 — the desktop «Меню» panel (boards DeskMenuOwner, DeskMenuStudent): places left, the person right ─────────────────────────────────────────────────────────────

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> PersonIn(string? hostRole, AccountSurface surface, string? email = null, bool personRequested = false,
        Action<ComponentParameterCollectionBuilder<LauncherSheet>>? sheet = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");

        List<Claim> claims = [new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())];
        if (hostRole is not null)
        {
            claims.Add(new(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()));
            claims.Add(new(ClaimTypes.Role, hostRole));
        }
        if (email is not null)
            claims.Add(new(ClaimTypes.Email, email));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CascadingValue<AccountSurface>>(c => c
                .Add(x => x.Value, surface)
                .AddChildContent<LauncherSheet>(s =>
                {
                    s.Add(x => x.PersonRequested, personRequested);
                    sheet?.Invoke(s);
                }));
    }

    private static AccountSurface PersonSurface(string name, string? publicHref = null, string? photo = null) =>
        new(name, name[..1], photo, null, [], [], [], AppFacet.Student, publicHref);

    [Fact]
    public void Panel_AStudentWithNoSpaceAndNoTeaching_SeesLearningStartAndAnEmailInsteadOfALink()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Марія Бондар"), "maria@example.com"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Equal(["/settings?active=payment-methods", "/settings?active=student-people", "/me/feed?group=enrollments", "/me/feed?group=favorites"], cut.FindAll(".dp-places .dp-key").Select(a => a.GetAttribute("href")!).ToArray());
        Assert.Equal(["/activate", "/onboarding/host"], cut.FindAll("a.dp-start").Select(a => a.GetAttribute("href")!).ToArray());
        Assert.Empty(cut.FindAll(".dp-spaces"));
        Assert.Empty(cut.FindAll(".dp-link"));
        Assert.Equal("maria@example.com", cut.Find(".dp-mail").TextContent.Trim());
        Assert.Contains("dp-card--bare", cut.Find(".dp-card").ClassList);          // no photo: the dashed frame and the big first letter
        Assert.Equal("М", cut.Find(".dp-initial").TextContent.Trim());
        Assert.Equal("Марія Бондар", cut.Find(".dp-name").TextContent.Trim());
    }

    [Fact]
    public void Panel_APhoto_ReplacesTheDashedFrame_AndALink_TheEmail()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль", "/p/olena-koval", "/img/olena.jpg"), "olena@example.com"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.DoesNotContain("dp-card--bare", cut.Find(".dp-card").ClassList);
        Assert.Equal("/img/olena.jpg", cut.Find("img.dp-photo").GetAttribute("src"));
        Assert.Equal("/p/olena-koval", cut.Find("a.dp-link").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".dp-mail"));
    }

    // #9026 — a link of the panel is already navigating, so the host must hear "navigate", not "close": its close path rewrites the address (it takes `?menu=` off), and that rewrite overruled the link.
    [Fact]
    public void Panel_ALink_RaisesOnNavigate_NotOnClose_AndTheScrimStillRaisesOnClose()
    {
        MenuBoardOn();
        var closed = 0;
        var navigated = 0;
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль"), personRequested: true, sheet: s => s
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => closed++))
            .Add(x => x.OnNavigate, EventCallback.Factory.Create(this, () => navigated++))));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-btns a.dp-btn")));

        cut.Find(".dp-btns a.dp-btn[href='/settings']").Click();

        Assert.Equal(1, navigated);
        Assert.Equal(0, closed);
    }

    [Fact]
    public void Panel_TheScrim_RaisesOnClose_NotOnNavigate()
    {
        MenuBoardOn();
        var closed = 0;
        var navigated = 0;
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль"), personRequested: true, sheet: s => s
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => closed++))
            .Add(x => x.OnNavigate, EventCallback.Factory.Create(this, () => navigated++))));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-btns a.dp-btn")));

        cut.Find(".ls-scrim--menu").Click();

        Assert.Equal(1, closed);
        Assert.Equal(0, navigated);
    }

    [Fact]
    public void Panel_ThePersonalBlockHoldsTheIconButtons_AndSignOutIsAPostForm()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        var hrefs = cut.FindAll(".dp-btns a.dp-btn").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal(["/settings?active=notifications", "/settings"], hrefs);
        Assert.NotNull(cut.Find(".dp-btns .flow-theme-switch"));
        var form = cut.Find("form.dp-out");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.Equal("/account/logout", form.GetAttribute("action"));
        Assert.NotNull(form.QuerySelector("button[aria-label]"));
    }

    [Fact]
    public void Panel_ASpaceOwner_SeesTheSpaceWithFourButtonsAndAnAccordion_AndOneCreateRow()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена Коваль")));

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".dp-space-mark").GetAttribute("aria-label")));
        Assert.Empty(cut.FindAll("a.dp-space-set"));
        cut.Find(".dp-space .dp-more").Click();
        var hrefs = cut.FindAll(".dp-space .dp-key").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Contains("/me/feed?group=payments", hrefs);
        Assert.Contains("/settings?active=space-subscription", hrefs);
        Assert.Single(cut.FindAll("a.dp-create"));
        Assert.Empty(cut.FindAll("a.dp-start"));
    }

    // #8935 — the person alone is what the avatar ASKED for, passed in by whoever opened the sheet; the sheet no longer reads it back from the address.
    [Fact]
    public void Panel_WhenThePersonWasRequested_LightsThePersonalBlock()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль"), personRequested: true));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Contains("dp--me", cut.Find(".dp").ClassList);
    }

    [Fact]
    public void Panel_OpenedWithoutTheRequest_ShowsThePlaces_EvenIfTheAddressStillCarriesIt()
    {
        MenuBoardOn();
        var parameters = PersonIn(null, PersonSurface("Олена Коваль"));   // registers first: services cannot be added once one has been resolved
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/me/feed?menu=me");
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.DoesNotContain("dp--me", cut.Find(".dp").ClassList);
    }
}
