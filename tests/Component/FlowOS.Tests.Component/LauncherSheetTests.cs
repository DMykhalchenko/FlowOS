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
    // D52-N1 / #9332: the person holds no creator role unless a test says otherwise (ViewAs / TeacherOrHost).
    public LauncherSheetTests() => ViewAs(AppFacet.Student);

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

    // #10763 — the sheet is mounted warm on every page load: a read that throws must not escape (bUnit fails the render on an unhandled exception, as the circuit would end).
    // A failed read of the sheet's own groups is the canon error state with a retry in the sheet; the retry draws the tiles once the read works.
    [Fact]
    public void AFailedRead_ShowsAnErrorWithARetryInTheSheet_AndDoesNotEscape_ThenTheRetryDrawsTheTiles()
    {
        _failingGroupReads = 1;

        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer .fer-retry")));
        Assert.Empty(TileHrefs(cut));

        cut.Find(".fer .fer-retry").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(TileHrefs(cut)));
        Assert.Empty(cut.FindAll(".fer"));
    }

    // #10763 — the facts (today's class, plans, rent) are the optional half of the menu: a failed read of them leaves the places drawn, with no error state.
    [Fact]
    public void AFailedReadOfTheFacts_LeavesThePlacesDrawn_WithoutAnErrorState()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var reader = NSubstitute.Substitute.For<FlowOS.Web.Feed.IMenuFactsReader>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(reader.ReadAsync(default, default, default, default),
            _ => Task.FromException<FlowOS.Web.Feed.MenuFacts>(new InvalidOperationException("read failed")));
        Services.AddSingleton(reader);

        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-tile")));
        Assert.Empty(cut.FindAll(".fer"));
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
        ViewAs(AppFacet.Teacher);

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
        ViewAs(AppFacet.Host);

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
            ViewAs(facet);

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
        ViewAs(AppFacet.Host);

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
        ViewAs(AppFacet.Host);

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
        ViewAs(AppFacet.Teacher);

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
            ViewAs(facet);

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
        ViewAs(AppFacet.Teacher);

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
        ViewAs(AppFacet.Host);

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
        ViewAs(facet);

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
        ViewAs(AppFacet.Teacher);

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
        ViewAs(facet);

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
        ViewAs(AppFacet.Teacher);

        var cut = Render(parameters);

        Assert.DoesNotContain(LauncherAccountTiles.FindHallHref, cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")));
    }

    // ── Release.Shell.MenuBoard (owner 2026-10-22, board Menu): the sections by what the person HAS ──────────────────────────────────────────────────────────────────────────────────────────────────

    private void MenuBoardAndOwnPagesOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.MenuOwnPages));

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
    public void MenuBoard_ATeacherWithAProfile_SeesTheTeachingTiles_AndTheCreateDoorUnderPlus()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));   // no tenant: a teacher with no space of their own

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        var hrefs = cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-tile").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal("/practitioner/schedule", hrefs[0]);                                           // the fact card
        Assert.Equal(["/practitioner/schedule", "/practitioner/students", "/practitioner/payments", "/practitioner/venues"], hrefs.Skip(1).Take(4));
        Assert.DoesNotContain("/practitioner/events/new", hrefs);                                    // D52-N14: no «Створити заняття» tile
        Assert.Equal(MenuTileRules.TilesPerPlace, hrefs.Length - 1);
        Assert.Empty(cut.FindAll("a.dp-start"));                              // the doors live under «+», not in the place
        cut.FindAll(".dp-row .dp-pl").Last().Click();
        Assert.Equal(["/onboarding/host"], cut.FindAll("a.dp-start").Select(a => a.GetAttribute("href")!).ToArray());   // «Стати викладачем» is not offered to one who teaches
    }

    // #10048 — the desktop board reports «workspace_tile_open» like the phone grid (#6275): every place tile and every «Усе про …» row carries the event, its facet and its tile.
    [Fact]
    public void MenuBoard_PlaceTiles_CarryTheTrackingAttributes_WithTheirFacetAndTileId()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        var tiles = cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-tile:not(.dp-tile--wide)");
        Assert.NotEmpty(tiles);
        Assert.All(tiles, a =>
        {
            Assert.Equal("workspace_tile_open", a.GetAttribute("data-track-click"));
            Assert.Equal("teacher", a.GetAttribute("data-track-click-facet"));
            Assert.False(string.IsNullOrEmpty(a.GetAttribute("data-track-click-tile")));
        });
        var students = tiles.Single(a => a.GetAttribute("href") == "/practitioner/students");
        Assert.Equal("my-students", students.GetAttribute("data-track-click-tile"));
    }

    [Fact]
    public void MenuBoard_AllScreenRows_CarryTheTrackingAttributes_WithTheirFacet()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        cut.Find("section[aria-labelledby='dp-h-teaching'] button.dp-pill").Click();
        var rows = cut.FindAll("a.dp-ar:not(.dp-ar--settings)");
        Assert.NotEmpty(rows);
        Assert.All(rows, a =>
        {
            Assert.Equal("workspace_tile_open", a.GetAttribute("data-track-click"));
            Assert.Equal("teacher", a.GetAttribute("data-track-click-facet"));
            Assert.Equal("row:" + a.GetAttribute("href"), a.GetAttribute("data-track-click-tile"));
        });
    }

    [Fact]
    public void MenuBoard_AStudentWithoutAProfile_HasNoTeachingGroup()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: false);
        var cut = Render(Student());

        Assert.Equal(2, cut.FindAll(".dp-row .dp-pl").Count);                 // «Навчання» and «+» — no «Викладання»
        cut.FindAll(".dp-row .dp-pl").Last().Click();
        Assert.NotEmpty(cut.FindAll("a.dp-start"));                           // the positive half
        Assert.Empty(cut.FindAll("#dp-h-teaching"));
    }

    // #12009 — a practitioner profile WITHOUT the teacher role (the demo seed's stand.student) has no place «Викладання»: every row of it and its «Налаштування»
    // (`/settings?place=teach`) ask the role, so the menu asks it too. The door «Стати викладачем» stays under «+», and the plate opens no teacher profile.
    [Fact]
    public void MenuBoard_AProfileWithoutTheTeacherRole_HasNoTeachingPlace_AndKeepsTheBecomeTeacherDoor()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Equal(2, cut.FindAll(".dp-row .dp-pl").Count);                 // «Навчання» and «+» — no «Викладання»
        Assert.Empty(cut.FindAll("#dp-h-teaching"));
        Assert.DoesNotContain(cut.FindAll("a").Select(a => a.GetAttribute("href")), h => h is not null && h.Contains("place=teach", StringComparison.Ordinal));
        cut.FindAll(".dp-row .dp-pl").Last().Click();
        Assert.Contains("/activate", cut.FindAll("a.dp-start").Select(a => a.GetAttribute("href")));
    }

    [Theory]
    [InlineData(true, "owner")]
    [InlineData(false, "administrator")]
    public void MenuBoard_TheSpaceHeader_NamesTheViewersOwnRoleInTheSpace(bool viewerIsOwner, string role)
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        var access = NSubstitute.Substitute.For<FlowOS.Web.Access.ISpaceAccessClient>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(access.GetAsync(default, default, default), new FlowOS.Web.Access.SpaceAccessView([], [], viewerIsOwner));
        Services.AddScoped(_ => access);
        ViewAs(AppFacet.Host);

        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.Contains(role, cut.Find("#dp-h-spaces .dp-space-role").TextContent));
        Assert.DoesNotContain(viewerIsOwner ? "administrator" : "owner", cut.Find("#dp-h-spaces .dp-space-role").TextContent);
    }

    // Board MenuPlacesSpace: the live-class tile, «Оплати» with its rose «N чекають» (an action, not a total), «Створити заняття».
    [Fact]
    public void MenuBoard_TheSpaceTiles_AreInTheBoardsOrder_AndThePaymentsOneCarriesItsCount()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);   // registers its own store — the counted one goes AFTER it, the last registration wins
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore(new Dictionary<string, int?> { [FeedGroupPolicy.PaymentsId] = 2 }));
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dp-t-n")));
        Assert.Contains("2", cut.Find(".dp-t-n").TextContent);
        var hrefs = cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal("/me/feed?group=studio&view=all", hrefs[0]);                                  // the fact card first, then the six tiles
        Assert.Equal("/me/feed?group=payments", hrefs[1]);                                         // «Оплати» is the first of the priority list
        Assert.DoesNotContain("/admin/schedule/new", hrefs);                                       // D52-N14: no «Створити заняття» tile
        Assert.InRange(hrefs.Length - 1, 1, MenuTileRules.TilesPerPlace);
    }

    // D52-N17 (#10622, behind Release.Menu.OwnPages) — «Мої викладачі», «Плани навчання» of a space lead to the pages of their own; with the flag off they stay settings categories (the tests above).
    [Fact]
    public void MenuBoard_OwnPagesOn_TheLearnersTeachersRowLeadsToItsPage()
    {
        MenuBoardAndOwnPagesOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-row .dp-pl")));
        cut.FindAll(".dp-row .dp-pl").First().Click();
        cut.Find("section[aria-labelledby='dp-h-learning'] button[data-testid='menu-all-about']").Click();

        Assert.Equal("/me/teachers", cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").First().GetAttribute("href"));
    }

    [Fact]
    public void MenuBoard_OwnPagesOn_ASpacesPlansAndPagesLeadToTheirPages()
    {
        MenuBoardAndOwnPagesOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile")));
        cut.Find("section[aria-labelledby='dp-h-spaces'] button.dp-pill").Click();

        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Contains("/admin/learning-paths", hrefs);
        Assert.DoesNotContain("/settings?active=space-learning-paths", hrefs);
        Assert.Contains("/admin/content", hrefs);
        Assert.DoesNotContain("/settings?active=space-pages", hrefs);
    }

    // The space's tiles (board MenuPlacesSpace); «Усе про простір» is its second level: Розклад / Люди / Гроші / Вміст (board MenuPlacesSpaceAll), then «Налаштування простору».
    [Fact]
    public void MenuBoard_ASpace_ShowsItsTiles_AndFourGroupsOnTheSecondLevel()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile")));
        Assert.Empty(cut.FindAll(".dp-ar"));                                                              // positive half is the tiles above
        cut.Find("section[aria-labelledby='dp-h-spaces'] button.dp-pill").Click();

        var shared = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        Assert.Equal([shared["Menu.D.GroupSchedule"].Value, shared["Menu.D.GroupPeople"].Value, shared["Menu.D.GroupMoney"].Value, shared["Menu.D.GroupContent"].Value],
            cut.FindAll(".dp-all .dp-all-h").Select(h => h.TextContent.Trim()).ToArray());                // Розклад / Люди / Гроші / Вміст
        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Contains("/me/feed?group=clients", hrefs);                                                  // #9300: «Учні»
        Assert.Contains("/practitioner/instructors", hrefs);                                           // «Ведучі» of the space is the page of the boards Leaders* — its own page since #9444 layer 6b, where «+ Запросити викладача» is (#9352)
        Assert.DoesNotContain("/me/feed?group=collaboration-requests", hrefs);                           // #9444: the row «Співпраця» went into «Ведучі → Запити від викладачів»                                         // not the old roster page
        Assert.Contains("/me/feed?group=payments", hrefs);
        Assert.Contains("/me/feed?group=payments&paylink=true", hrefs);                                      // «Каса» opens the sheet «Посилання на оплату» over «Оплати» (#10670)
        Assert.Contains("/admin/schedule/import", hrefs);
        Assert.Contains("/admin/shop/products", hrefs);
        Assert.Contains("/settings?active=space-pages", hrefs);
        Assert.Contains("/settings?active=space-learning-paths", hrefs);
        Assert.Equal("/settings?place=space", cut.Find(".dp-ar--settings").GetAttribute("href"));        // «Налаштування простору» is the page narrowed to the space (D52-N9 / D52-N12), not a tree in the menu
        Assert.Empty(cut.FindAll(".dp-ar-list--nested"));

        cut.FindAll(".dp-row .dp-pl").First().Click();                                                    // another place: its own tiles, nothing of the space
        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile"));
        Assert.Empty(cut.FindAll(".dp-all"));
    }

    // «Нагороди» (D52-X45, #6274): a row after «Ведучі» in «Люди» behind the release flag, never a tile.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MenuBoard_ASpace_HasTheRewardsRow_OnlyWhenTheFlagIsOn_AndNeverAsATile(bool flagOn)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.GamificationOwnerRules)
            : new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile")));
        Assert.DoesNotContain(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile"), a => a.GetAttribute("href") == "/admin/gamification");
        cut.Find("section[aria-labelledby='dp-h-spaces'] button.dp-pill").Click();

        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray();
        if (flagOn)
            Assert.Equal(Array.IndexOf(hrefs, "/practitioner/instructors") + 1, Array.IndexOf(hrefs, "/admin/gamification"));
        else
            Assert.DoesNotContain("/admin/gamification", hrefs);
    }

    [Fact]
    public void MenuBoard_ATeacherWithoutASpace_HasTheirGroupsAndSettingsOnTheSecondLevel()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] button.dp-pill")));
        cut.Find("section[aria-labelledby='dp-h-teaching'] button.dp-pill").Click();

        Assert.Equal(["/practitioner/schedule", "/practitioner/students", "/practitioner/collaborations", "/practitioner/venues", "/practitioner/find-space",
            "/me/feed?group=studio-relations&view=leases", "/settings?active=pages", "/settings?active=learning-paths"],
            cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray());
        Assert.Equal("/settings?place=teach", cut.Find(".dp-ar--settings").GetAttribute("href"));
    }

    // D52-N13 layer 4: «Усе про навчання» is the second level — its rows replace the tiles, «‹» brings them back; «Дисципліни», a category with no row in the list, is under «Налаштування».
    [Fact]
    public void MenuBoard_Learning_ShowsItsTiles_AndItsRowsOnlyOnTheSecondLevel()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-row .dp-pl")));
        cut.FindAll(".dp-row .dp-pl").First().Click();
        Assert.Contains("/practitioners", cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").Select(a => a.GetAttribute("href")));
        Assert.Empty(cut.FindAll(".dp-ar"));
        cut.Find("section[aria-labelledby='dp-h-learning'] button[data-testid='menu-all-about']").Click();
        Assert.Equal("/settings?active=student-people", cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").First().GetAttribute("href"));
        var rows = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)");
        Assert.Equal("/me/payments", rows.Last().GetAttribute("href"));   // D52-X3: «Мої оплати» is the last row, beside «Довіра», and not a tile
        Assert.Equal("My payments", rows.Last().TextContent.Trim());
        Assert.DoesNotContain("/me/payments", cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").Select(a => a.GetAttribute("href")));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile"));
        Assert.Equal("/settings?place=learn", cut.Find(".dp-ar--settings").GetAttribute("href"));
        cut.Find(".dp-all-back").Click();
        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile"));
    }

    // D52-P11 (#10630, board MenuPlacesStudentProfile): «Profile · N of M ›» at the right of «Навчання» while the student's profile is not complete; it opens the
    // student's checklist. Complete, or not read — nothing.
    private void StudentChecklistIs(FlowOS.Web.Profile.StudentProfileChecklist? checklist)
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        NSubstitute.SubstituteExtensions.Returns(
            client.GetAsync(NSubstitute.Arg.Any<ClaimsPrincipal>(), NSubstitute.Arg.Any<PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(checklist));
        Services.AddSingleton(client);
    }

    private static FlowOS.Web.Profile.StudentProfileChecklist StudentChecklist(string? email) =>
        FlowOS.Web.Profile.StudentProfileChecklist.For(new(HasPhoto: true, DisplayName: "Марія Бондар", Phone: "+380501112233", Email: email, Interests: 1, FollowsAnyone: false));

    [Fact]
    public void MenuBoard_Learning_ShowsTheProfileCount_WhileTheProfileIsIncomplete_AndItOpensTheChecklist()
    {
        MenuBoardOn();
        StudentChecklistIs(StudentChecklist(email: null));

        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("section[aria-labelledby='dp-h-learning'] [data-testid=menu-profile-count]")));
        var link = cut.Find("section[aria-labelledby='dp-h-learning'] [data-testid=menu-profile-count]");
        Assert.Equal("Profile · 4 of 5 ›", link.TextContent.Trim());
        Assert.Equal("/settings?place=learn&open=profile", link.GetAttribute("href"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuBoard_Learning_HasNoProfileCount_WhenTheProfileIsComplete_OrWasNotRead(bool read)
    {
        MenuBoardOn();
        StudentChecklistIs(read ? StudentChecklist(email: "maria@example.com") : null);

        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning']")));
        Assert.Empty(cut.FindAll("[data-testid=menu-profile-count]"));
    }

    [Fact]
    public void MenuBoard_Teaching_ShowsTheVisibilityCount_AndItOpensTheTeachersVisibilityChecklist()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true, disciplines: 1);
        var visibility = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.ITeacherVisibilityClient>();
        var items = new[] { FlowOS.Web.SEO.VisibilityItem.Photo, FlowOS.Web.SEO.VisibilityItem.AboutMe, FlowOS.Web.SEO.VisibilityItem.Disciplines, FlowOS.Web.SEO.VisibilityItem.Contact, FlowOS.Web.SEO.VisibilityItem.ClassesInTwoWeeks, FlowOS.Web.SEO.VisibilityItem.PageAddress };
        var checklist = new FlowOS.Web.SEO.TeacherVisibilityChecklist([.. items.Select((item, i) => new FlowOS.Web.SEO.VisibilityItemState(item, i < 4))]);
        NSubstitute.SubstituteExtensions.Returns(
            visibility.GetAsync(NSubstitute.Arg.Any<PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult<FlowOS.Web.Practitioner.TeacherVisibility?>(new(checklist, null)));
        Services.AddSingleton(visibility);

        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-row .dp-pl")));
        cut.FindAll(".dp-row .dp-pl").First(b => b.TextContent.Contains("Teaching", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("section[aria-labelledby='dp-h-teaching'] [data-testid=menu-profile-count]")));
        var link = cut.Find("section[aria-labelledby='dp-h-teaching'] [data-testid=menu-profile-count]");
        Assert.Equal("Profile · 4 of 6 ›", link.TextContent.Trim());
        Assert.Equal("/settings?place=teach&open=visibility", link.GetAttribute("href"));
    }

    // #9147 — the head of a space block is the space's mark, not its name: the logo when the space has one, the monogram when it has not; the name is the mark's title and label.
    [Fact]
    public void MenuBoard_ASpaceWithoutALogo_ShowsItsMonogramOnItsPlaceMark()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-pl-mark--space")));
        var mark = cut.Find(".dp-pl-mark--space");
        Assert.Equal("ПД", mark.TextContent.Trim());
        Assert.Empty(mark.QuerySelectorAll("img"));
        Assert.Equal("Простір Дихання", cut.Find(".dp-pl-mark--space + .dp-pl-lb").TextContent.Trim());   // the place is named under its mark
    }

    [Fact]
    public void MenuBoard_ASpaceWithALogo_ShowsTheImage_NotTheMonogram()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання", logoRef: "logos/pd.png");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-pl-mark--space img.dp-space-logo")));
        Assert.Equal("/media/logos/pd.png", cut.Find(".dp-pl-mark--space img.dp-space-logo").GetAttribute("src"));
        Assert.DoesNotContain("ПД", cut.Find(".dp-pl-mark--space").TextContent);                     // the positive half is the image above; the monogram is its fallback only
        Assert.Equal("Простір Дихання", cut.Find(".dp-pl-mark--space + .dp-pl-lb").TextContent.Trim());
    }

    // Board MenuPlacesStudent: the learning place's glyphs are the boards' own small ones (a heart, a compass), «Мої оплати» is a pill with the hryvnia glyph, «Усе про навчання» one with dots —
    // the huge filled heart of the first build (the workspace glyph scaled to its tile) is gone.
    [Fact]
    public void MenuBoard_Learning_DrawsTheBoardsGlyphsAtTheirSize_AndHasNoMyPaymentsTile()
    {
        MenuBoardOn();
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile")));
        var glyphs = cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile svg");
        Assert.InRange(glyphs.Count, 1, MenuTileRules.TilesPerPlace);                                          // D52-N18: at most four tiles, each with its glyph
        Assert.All(glyphs, g => Assert.Equal("24", g.GetAttribute("width")));
        var shared = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();
        // D52-N18 (owner 17.11): «Мої оплати» is not a tile — the student's «Оплати» is the history cell; saved payment methods are a row in settings. The pills are «Усе про навчання» and «Налаштування».
        Assert.DoesNotContain(cut.FindAll("section[aria-labelledby='dp-h-learning'] a.dp-tile"), a => a.TextContent.Trim() == shared["Menu.D.MyPayments"].Value);
        Assert.DoesNotContain(cut.FindAll("section[aria-labelledby='dp-h-learning'] a.dp-pill"), a => a.TextContent.Trim() == shared["Menu.D.MyPayments"].Value);
        Assert.Contains(cut.FindAll("section[aria-labelledby='dp-h-learning'] a.dp-pill"), a => a.GetAttribute("href") == "/settings?place=learn");
    }

    // «Мої запити» (MenuPlacesStudentAllSeek, #12147): a row of «Усе про навчання» right after «Мої оплати», never a tile, and only with
    // Release.Relationships.Seek on — the flag off is the control that the row comes from the flag.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuBoard_Learning_MySeekRequestsRow_FollowsMyPayments_OnlyWithTheSeekFlag(bool seekOn)
    {
        var on = new List<FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag> { FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard };
        if (seekOn)
            on.Add(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate([.. on]));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile")));
        cut.Find("section[aria-labelledby='dp-h-learning'] button[data-testid='menu-all-about']").Click();

        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToList();
        var payments = hrefs.IndexOf("/me/payments");
        Assert.True(payments >= 0);
        if (seekOn)
            Assert.Equal("/me/requests", hrefs[payments + 1]);
        else
            Assert.DoesNotContain("/me/requests", hrefs);
        Assert.DoesNotContain(cut.FindAll("a.dp-tile"), a => a.GetAttribute("href") == "/me/requests");
    }

    // «Попит поруч» (MenuPlacesTeachAllDemand, D52-X63e; #12375): after the collaboration row of «Усе про викладання», never a tile, only with the seek flag.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuBoard_Teaching_DemandNearbyRow_FollowsCollaboration_OnlyWithTheSeekFlag(bool seekOn)
    {
        var on = new List<FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag> { FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard };
        if (seekOn)
            on.Add(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate([.. on]));
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] button.dp-pill")));
        Assert.DoesNotContain(cut.FindAll("a.dp-tile"), a => a.GetAttribute("href") == "/practitioner/demand");
        cut.Find("section[aria-labelledby='dp-h-teaching'] button.dp-pill").Click();

        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToList();
        var collaboration = hrefs.IndexOf("/practitioner/collaborations");
        Assert.True(collaboration >= 0);
        if (seekOn)
            Assert.Equal("/practitioner/demand", hrefs[collaboration + 1]);
        else
            Assert.DoesNotContain("/practitioner/demand", hrefs);
    }

    [Fact]
    public void MenuBoard_Learning_HasNoCountOnItsTilesOrRows()
    {
        MenuBoardOn();
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile"));   // the positive half
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-t-n"));
        cut.Find("section[aria-labelledby='dp-h-learning'] button[data-testid='menu-all-about']").Click();
        Assert.NotEmpty(cut.FindAll(".dp-all .dp-ar"));
        Assert.Empty(cut.FindAll(".dp-all .dp-ar-n"));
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
    // A person who holds BOTH creator roles: ViewAs holds one facet only, so the always-allowing check of the context is registered again (the last registration wins).
    private void HoldsTeacherAndHost() =>
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck>(sp => new FlowOS.Web.Security.ClientPermissionCheck(sp.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationService>()));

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

    private int _failingGroupReads;

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> Student()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore { FailingGroupReads = _failingGroupReads });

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
        ViewAs(role == FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host ? AppFacet.Host : AppFacet.Teacher);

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
        // #10763 — the first N reads of the groups fail, so the error state of the sheet and its retry can be tested.
        public int FailingGroupReads { get; set; }

        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            if (FailingGroupReads > 0)
            {
                FailingGroupReads--;
                throw new InvalidOperationException("read failed");
            }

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
        Action<ComponentParameterCollectionBuilder<LauncherSheet>>? sheet = null, bool confirmed = true)
    {
        var identities = NSubstitute.Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>();
        NSubstitute.SubstituteExtensions.Returns(
            identities.ReadAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            new FlowOS.Web.Account.AccountIdentity(FlowOS.Modules.Platform.Domain.Identity.AccountKeyKind.Telegram, null, confirmed ? email : null, null));
        Services.AddSingleton(identities);
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");

        List<Claim> claims = [new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())];
        if (hostRole is not null)
        {
            claims.Add(new(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()));
            claims.Add(new(ClaimTypes.Role, hostRole));
            ViewAs(hostRole == FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host ? AppFacet.Host : AppFacet.Teacher);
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
        var learnHrefs = cut.FindAll(".dp-places .dp-tile").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal(["/me/feed?group=favorites", "/practitioners"], learnHrefs.Take(2));                  // the priority list: «Обране», «Знайти заняття», then what the person holds
        Assert.InRange(learnHrefs.Length, 2, MenuTileRules.TilesPerPlace);
        cut.Find(".dp-places button[data-testid='menu-all-about']").Click();
        Assert.Equal("/settings?active=student-people", cut.FindAll(".dp-places .dp-all .dp-ar").First().GetAttribute("href"));
        Assert.Empty(cut.FindAll("a.dp-start"));                                  // the doors are under «+»
        cut.FindAll(".dp-row .dp-pl").Last().Click();
        Assert.Equal(["/activate", "/onboarding/host"], cut.FindAll("a.dp-start").Select(a => a.GetAttribute("href")!).ToArray());
        Assert.Empty(cut.FindAll(".dp-spaces"));
        Assert.Empty(cut.FindAll(".dp-link"));
        Assert.Equal("maria@example.com", cut.Find(".dp-mail").TextContent.Trim());
        Assert.Contains("dp-card--bare", cut.Find(".dp-card").ClassList);          // no photo: the dashed frame and the big first letter
        Assert.Equal("М", cut.Find(".dp-initial").TextContent.Trim());
        Assert.Equal("Марія Бондар", cut.Find(".dp-name").TextContent.Trim());
    }

    // #12190 — the address under the name is a CONFIRMED one: an e-mail claim never confirmed shows nothing there.
    [Fact]
    public void Panel_AnAddressNeverConfirmed_IsNotShownUnderTheName()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Марія Бондар"), "maria@example.com", confirmed: false));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Equal("Марія Бондар", cut.Find(".dp-name").TextContent.Trim());
        Assert.Empty(cut.FindAll(".dp-mail"));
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

    [Fact]
    public void Panel_ThePlate_OfATeacherWithAProfile_OpensTheOwnProfile_AndTheSlugLineStays()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль", "/p/olena-koval", "/img/olena.jpg"), "olena@example.com"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.dp-who")));
        Assert.Equal("/practitioner/profile", cut.Find("a.dp-who").GetAttribute("href"));
        Assert.Equal("Олена Коваль", cut.Find("a.dp-who .dp-name").TextContent.Trim());
        Assert.Equal("/p/olena-koval", cut.Find("a.dp-link").GetAttribute("href"));
    }

    [Fact]
    public void Panel_ThePlate_WithNoPractitionerProfile_IsNotALink()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: false);
        var cut = Render(PersonIn(null, PersonSurface("Марія Бондар"), "maria@example.com"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-name")));
        Assert.Empty(cut.FindAll("a.dp-who"));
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

    // #11996 (boards MeTeacherPro, DeskMenuTeacherPro) — the crown key follows «Налаштування» and leads where the shell resolved it; without it the block keeps its base keys.
    [Fact]
    public void Panel_ATeacherOfferedPro_HasTheCrownKeyAfterSettings_ToHerPlansPage()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль") with { ProKeyHref = "/practitioner/settings/billing/plans" }));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        var hrefs = cut.FindAll(".dp-btns a.dp-btn").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal(["/settings?active=notifications", "/settings", "/practitioner/settings/billing/plans"], hrefs);
        var key = cut.Find(".dp-btns a.dp-btn[href='/practitioner/settings/billing/plans']");
        Assert.Equal("Unlock Pro", key.GetAttribute("aria-label"));
        Assert.Equal("Unlock Pro", key.GetAttribute("title"));
    }

    [Fact]
    public void Panel_ASpaceOwner_SeesTheSpaceWithFourButtonsAndAnAccordion_AndOneCreateRow()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена Коваль")));

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".dp-pl-mark--space + .dp-pl-lb").TextContent.Trim()));
        Assert.Empty(cut.FindAll("a.dp-space-set"));
        cut.Find("section[aria-labelledby='dp-h-spaces'] button.dp-pill").Click();
        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Contains("/me/feed?group=payments", hrefs);
        Assert.Equal("/settings?place=space", cut.Find(".dp-ar--settings").GetAttribute("href"));
        cut.Find(".dp-all-back").Click();
        Assert.Empty(cut.FindAll("a.dp-start"));
        cut.FindAll(".dp-row .dp-pl").Last().Click();
        Assert.Equal(["/activate", "/onboarding/host"], cut.FindAll("a.dp-start").Select(a => a.GetAttribute("href")!).ToArray());   // under «+»: both doors, the owner does not teach yet
    }

    // StudioTime on a fixed instant (replacing the suite's default): the component's clock and the fixture's read one `now`.
    private DateTimeOffset PinClockAt(DateTimeOffset instant)
    {
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new PinnedClock(instant)));
        return instant;
    }

    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private void GivenFacts(FlowOS.Web.Feed.MenuFacts facts)
    {
        var reader = NSubstitute.Substitute.For<FlowOS.Web.Feed.IMenuFactsReader>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(reader.ReadAsync(default, default, default, default), Task.FromResult(facts));
        Services.AddSingleton(reader);
    }

    // Board MenuPlacesSpace: «Розклад · сьогодні» names the class on now, with «іде зараз · далі …» under it.
    [Fact]
    public void Tiles_TheSpaceScheduleTile_NamesTheLiveClass_AndTheNextOne()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        var now = PinClockAt(new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero));   // «іде зараз» is a question about the clock: pin it, never read the wall
        var live = new FlowOS.Web.Feed.MenuClassFact("Мобільність", now.AddMinutes(-20), now.AddMinutes(40));
        var next = new FlowOS.Web.Feed.MenuClassFact("Вечірня віньяса", now.AddHours(5), now.AddHours(6));
        GivenFacts(new(new(live, next), null, [], 0, false));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.Contains("Мобільність", cut.Find(".dp-tile--wide .dp-t-title").TextContent));
        Assert.Contains("is-live", cut.Find(".dp-tile--wide .dp-t-sub").ClassList);
        Assert.Contains("Вечірня віньяса", cut.Find(".dp-tile--wide .dp-t-sub").TextContent);
    }

    // Board MenuPlacesLandlord: a space that lets its halls has «Запити на оренду» as a tile, and its head says so; without it the tile is absent.
    [Fact]
    public void Tiles_ASpaceThatLetsItsHalls_HasTheRentalRequestsTile_AndOneThatDoesNotHasNot()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        GivenFacts(new(null, null, [], 0, LetsHalls: true));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.Contains("/me/feed?group=host-leases", cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Select(a => a.GetAttribute("href"))));
        Assert.InRange(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Count - 1, 1, MenuTileRules.TilesPerPlace);
    }

    [Fact]
    public void Tiles_ASpaceThatDoesNotLetItsHalls_HasNoRentalRequestsTile()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        GivenFacts(new(null, null, [], 0, LetsHalls: false));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile")));
        Assert.DoesNotContain("/me/feed?group=host-leases", cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Select(a => a.GetAttribute("href")));
    }

    // #11641: with requests waiting, the tile and the row lead to them — the space's «Зали», where each has «Підтвердити».
    // «Запити на оренду» counts the requests that wait for the space's answer (D52-N7: a count only on an action), on the tile and on the row of the second level.
    [Fact]
    public void Tiles_TheRentalRequestsTile_CountsTheRequestsWaitingForTheSpace_OnTheTileAndTheRow()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        GivenFacts(new(null, null, [], 0, LetsHalls: true, Rents: false, RentalRequests: 2));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile")));
        var tile = cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Single(a => a.GetAttribute("href") == "/me/feed?group=studio&view=halls");
        Assert.Equal("2", tile.QuerySelector(".dp-t-n")!.TextContent.Trim());
        cut.Find("section[aria-labelledby='dp-h-spaces'] button.dp-pill").Click();
        Assert.Equal("2", cut.FindAll(".dp-all .dp-ar").Single(a => a.GetAttribute("href") == "/me/feed?group=studio&view=halls").QuerySelector(".dp-ar-n")!.TextContent.Trim());
    }

    [Fact]
    public void Tiles_ASpaceWithNoRequestsWaiting_ShowsNoCountOnTheRentalRequestsTile()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        GivenFacts(new(null, null, [], 0, LetsHalls: true, Rents: false, RentalRequests: 0));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile")));
        var tile = cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Single(a => a.GetAttribute("href") == "/me/feed?group=host-leases");
        Assert.Empty(tile.QuerySelectorAll(".dp-t-n"));
    }

    // Board MenuPlacesRenter: a teacher with no space who rents gets «Оренда» with the number of charges due.
    [Fact]
    public void Tiles_ATeacherWhoRents_HasTheRentTileWithItsDueCount()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        GivenFacts(new(null, new("Вечірня віньяса", PinClockAt(new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero)).AddHours(3), new DateTimeOffset(2026, 11, 2, 14, 0, 0, TimeSpan.Zero), "Світлий зал"), [], RentDue: 1, LetsHalls: false, Rents: true));
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Find("section[aria-labelledby='dp-h-teaching'] .dp-tile--wide").TextContent));
        var rent = cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-tile").Single(a => a.GetAttribute("href")!.EndsWith("view=leases", StringComparison.Ordinal));
        Assert.Equal("1", rent.QuerySelector(".dp-t-n")!.TextContent.Trim());
    }

    // D52-X44 (#11629, board MenuPlacesLearnMemberships): «Мої абонементи» is the first chip of «Навчання».
    [Fact]
    public void TheLearningPlace_HasTheChipMyMemberships_Before_TheAllAboutOne()
    {
        MenuBoardOn();
        GivenFacts(new(null, null, [], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() =>
        {
            var chip = cut.Find("[data-testid='menu-my-memberships']");
            Assert.Equal("/me/memberships", chip.GetAttribute("href"));
            var pills = cut.FindAll(".dp-pills .dp-pill").Select(p => p.GetAttribute("data-testid")).ToList();
            Assert.Equal("menu-my-memberships", pills.First());
        });
    }

    // D52-X29 / D52-X29b (#11658, board MenuPlacesLearnPropose): «Навчання» reads «Мої абонементи · Запропонувати · Усе про навчання», and «Налаштування»
    // stays as a desk-only last pill (a phone reaches the settings through the row in «Усе про навчання»).
    [Fact]
    public void TheLearningPlace_HasThePillPropose_BetweenMembershipsAndAllAbout_AndSettingsIsDeskOnly()
    {
        MenuBoardOn();
        GivenFacts(new(null, null, [], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() =>
        {
            var pills = cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-pills .dp-pill").ToList();
            Assert.Equal(["menu-my-memberships", "menu-propose", "menu-all-about", "menu-learn-settings"], pills.Select(p => p.GetAttribute("data-testid")));
            Assert.Equal("Propose", pills[1].TextContent.Trim());
            Assert.Contains("dp-pill--desk", pills[3].ClassList);
            Assert.DoesNotContain(pills.Take(3), p => p.ClassList.Contains("dp-pill--desk"));
        });
    }

    [Fact]
    public async Task PressingPropose_OpensTheProposeSheet_AndClosesTheMenu()
    {
        MenuBoardOn();
        GivenFacts(new(null, null, [], 0, false));
        var closed = 0;
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<LauncherSheet>(s => s.Add(x => x.OnClose, EventCallback.Factory.Create(this, () => closed++))));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='menu-propose']")));

        await cut.Find("[data-testid='menu-propose']").ClickAsync(new());

        Assert.True(Services.GetRequiredService<FlowOS.Web.Relationships.ProposeSessionState>().IsOpen);
        Assert.Equal(1, closed);
    }

    // Author of the boards, 02.11: a tap on a plan opens THAT plan's card; «Ще N ›» the cell with all of them.
    [Fact]
    public void Tiles_APlanLinksToItsOwnCard_AndMoreLinksToTheWholeCell()
    {
        MenuBoardOn();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        GivenFacts(new(null, null, [new("Основи віньяси", "Марія Б.", 3, 8, first), new("Пілатес для спини", "Простір Дихання", 5, 6, second), new("Хатха", null, 1, 6, Guid.NewGuid())], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".dp-band").Count));
        Assert.Equal([$"/me/feed?group=enrollments&item={first}", $"/me/feed?group=enrollments&item={second}"], cut.FindAll(".dp-band").Select(a => a.GetAttribute("href")!).ToArray());   // in the order the reader gave (it puts the nearest to the end first)
        Assert.Equal("/me/plans", cut.Find(".dp-more-plans").GetAttribute("href"));   // D52-X44 (#11633): «Ще N ›» opens the page «Мої плани», no longer the cell
        Assert.Equal("/me/plans", cut.Find(".dp-tile--plans .dp-t-eyebrow").GetAttribute("href"));   // the head «Мої плани · N» leads to the page as well
    }

    [Fact]
    public void Tiles_OnePlanLinksToItsOwnCard()
    {
        MenuBoardOn();
        var id = Guid.NewGuid();
        GivenFacts(new(null, null, [new("Хатха для початківців", null, 1, 6, id)], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.Equal($"/me/feed?group=enrollments&item={id}", cut.Find(".dp-tile--wide").GetAttribute("href")));
    }

    // Author of the boards, 02.11: up to 12 steps — a segment per step; from 13 — one solid bar, «k з n» in the caption.
    [Theory]
    [InlineData(12, false)]
    [InlineData(13, true)]
    public void Tiles_APlanBar_IsSegmentsUpToTwelveSteps_AndSolidFromThirteen(int steps, bool solid)
    {
        MenuBoardOn();
        GivenFacts(new(null, null, [new("Довгий курс", null, 4, steps, Guid.NewGuid())], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-tile--wide .dp-bar")));
        Assert.Equal(solid, cut.FindAll(".dp-tile--wide progress.dp-bar--solid").Count == 1);
        Assert.Equal(solid ? 0 : steps, cut.FindAll(".dp-tile--wide .dp-bar > i").Count);
        Assert.Contains($"4 ", cut.Find(".dp-tile--wide .dp-t-eyebrow").TextContent);                // «k з n» stays in the caption either way
    }

    // Author of the boards, 02.11: «Моє наступне» opens THAT class (/me/event/{SlotId}, the host's view).
    [Fact]
    public void Tiles_TheNextClassOfATeacher_OpensThatClass()
    {
        MenuBoardOn();
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var slot = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 11, 2, 13, 0, 0, TimeSpan.Zero);
        GivenFacts(new(null, new("Вечірня віньяса", start, start.AddHours(1), "Світлий зал", SlotId: slot), [], 0, false));
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.Equal($"/me/event/{slot}", cut.Find("section[aria-labelledby='dp-h-teaching'] .dp-tile--wide").GetAttribute("href")));
    }

    // Board MenuPlacesPlans: several plans — «Мої плани · N», two bands and «Ще N ›»; one plan is the big tile.
    [Fact]
    public void Tiles_SeveralPlans_ShowTwoBands_AndAMoreLink_OnePlanShowsTheBigTile()
    {
        MenuBoardOn();
        GivenFacts(new(null, null, [new("Основи віньяси", "Марія Б.", 3, 8), new("Пілатес для спини", "Простір Дихання", 5, 6), new("Хатха", null, 1, 6)], 0, false));
        var many = Render(Student());

        many.WaitForAssertion(() => Assert.Equal(2, many.FindAll(".dp-band").Count));
        Assert.Single(many.FindAll(".dp-more-plans"));
        Assert.Equal(["Марія Б.", "Простір Дихання"], many.FindAll(".dp-band .dp-band-owner").Select(o => o.TextContent.Trim()).ToArray());   // the owner tells two plans apart
        Assert.Empty(many.FindAll(".dp-tile--wide .dp-bar + .dp-bar"));
    }

    [Fact]
    public void Tiles_OnePlan_IsTheBigTileWithItsBar_AndNoMoreLink()
    {
        MenuBoardOn();
        GivenFacts(new(null, null, [new("Хатха для початківців", null, 1, 6)], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.Contains("Хатха для початківців", cut.Find(".dp-tile--wide .dp-t-title").TextContent));
        Assert.Single(cut.FindAll(".dp-tile--wide .dp-bar"));
        Assert.Equal(6, cut.FindAll(".dp-tile--wide .dp-bar > i").Count);                 // one segment per step (boards MenuPlacesStudent, MenuPlacesPlans)
        Assert.Single(cut.FindAll(".dp-tile--wide .dp-bar > i.is-on"));                    // «1 з 6»
        Assert.Empty(cut.FindAll(".dp-more-plans"));
        Assert.Empty(cut.FindAll(".dp-band"));
    }

    // D52-N13 / DEC-395: the row of places switches only the content of the menu. The address stays where it was and the right part («Я») is the same markup after every pick; the rail
    // is not this component's, and there is no active facet left for a pick to write (#9332).
    [Fact]
    public void Panel_PickingAPlace_ChangesOnlyTheContent_NotTheAddressNorTheRightPart()
    {
        MenuBoardOn();
        GivenSpaceNamed("Простір Дихання");
        GivenPractitionerProfile(has: true);
        HoldsTeacherAndHost();                                                // #12009: «Викладання» needs the teacher role beside the space's
        var parameters = PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена Коваль"));
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        var cut = Render(parameters);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        var address = nav.Uri;
        var right = cut.Find(".dp-me").InnerHtml;
        var places = cut.FindAll(".dp-row .dp-pl");
        Assert.Equal(4, places.Count);                                       // «Навчання» · «Викладання» · the space · «+»

        for (var i = 0; i < places.Count; i++)
        {
            cut.FindAll(".dp-row .dp-pl")[i].Click();

            Assert.Equal(address, nav.Uri);
            Assert.Equal(right, cut.Find(".dp-me").InnerHtml);
            Assert.Single(cut.FindAll(".dp-row .dp-pl.is-on"));
        }
    }

    // #8935 — the person alone is what the avatar ASKED for, passed in by whoever opened the sheet; the sheet no longer reads it back from the address.
    [Fact]
    public void Panel_WhenThePersonWasRequested_LightsThePersonalBlock()
    {
        MenuBoardOn();
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль"), personRequested: true));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Contains("dp--me", cut.Find(".dp").ClassList);
        Assert.Contains("ls-sheet--me", cut.Find("section.ls-sheet").ClassList);   // #9566 — the sheet itself says so, for the tablet band's panel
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
        Assert.DoesNotContain("ls-sheet--me", cut.Find("section.ls-sheet").ClassList);
    }
}
