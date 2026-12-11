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

// The «Меню» sheet (#6368; board Menu, DeskMenu from 1024 px): the places of what the person HAS. The old tile grid went with Release.Shell.MenuBoard (#10828 layer 7b).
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

        Assert.NotEmpty(cut.FindAll("a.dp-tile"));
    }

    // #10763 — the sheet is mounted warm on every page load: a read that throws must not escape (bUnit fails the render on an unhandled exception, as the circuit would end).
    // A failed read of the sheet's own groups is the canon error state with a retry in the sheet; the retry draws the tiles once the read works.
    [Fact]
    public void AFailedRead_ShowsAnErrorWithARetryInTheSheet_AndDoesNotEscape_ThenTheRetryDrawsTheTiles()
    {
        _failingGroupReads = 1;

        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer .fer-retry")));

        cut.Find(".fer .fer-retry").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.dp-tile")));
        Assert.Empty(cut.FindAll(".fer"));
    }

    // #10763 — the facts (today's class, plans, rent) are the optional half of the menu: a failed read of them leaves the places drawn, with no error state.
    [Fact]
    public void AFailedReadOfTheFacts_LeavesThePlacesDrawn_WithoutAnErrorState()
    {
        GivenSpaceNamed("Простір Дихання");
        var reader = NSubstitute.Substitute.For<FlowOS.Web.Feed.IMenuFactsReader>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(reader.ReadAsync(default, default, default, default),
            _ => Task.FromException<FlowOS.Web.Feed.MenuFacts>(new InvalidOperationException("read failed")));
        Services.AddSingleton(reader);

        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-tile")));
        Assert.Empty(cut.FindAll(".fer"));
    }

    // ── Owner 2026-10-22, board Menu: the sections by what the person HAS ──────────────────────────────────────────────────────────────────────────────────────────────────

    private void GivenSpaceNamed(string name, string? logoRef = null)
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Admin.IStudioSettingsClient>();
        NSubstitute.SubstituteExtensions.Returns(
            client.GetAsync(NSubstitute.Arg.Any<TenantId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult<FlowOS.Web.Admin.StudioSettingsDto?>(new FlowOS.Web.Admin.StudioSettingsDto(name, null, null, null, null, "Europe/Kyiv", false, false, LogoRef: logoRef)));
        Services.AddSingleton(client);
    }

    // ── D52-N12 / #8861 layer 3 — one markup for the panel and the phone's sheet ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void MenuBoard_TheSheetHasAGrabHandle_ForTheSwipeOnAPhone()
    {
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll(".dp"));                                   // the positive half: the sheet is the board's
        Assert.NotEmpty(cut.FindAll("section.ls-sheet--menu > .ls-grab"));
    }

    [Fact]
    public void MenuBoard_ATeacherWithAProfile_SeesTheTeachingTiles_AndTheCreateDoorUnderPlus()
    {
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

    // The space's tiles (board MenuPlacesSpace); «Усе про простір» is its second level: Розклад / Люди / Гроші / Вміст (board MenuPlacesSpaceAll), then «Налаштування простору».
    [Fact]
    public void MenuBoard_ASpace_ShowsItsTiles_AndFourGroupsOnTheSecondLevel()
    {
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
        Assert.Contains("/admin/content", hrefs);
        Assert.Contains("/admin/learning-paths", hrefs);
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
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.GamificationOwnerRules)
            : new OffReleaseFlagGate());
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
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] button.dp-pill")));
        cut.Find("section[aria-labelledby='dp-h-teaching'] button.dp-pill").Click();

        Assert.Equal(["/practitioner/schedule", "/practitioner/students", "/practitioner/collaborations", "/practitioner/venues", "/practitioner/find-space",
            "/me/feed?group=studio-relations&view=leases", "/practitioner/content", "/practitioner/learning-paths"],
            cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray());
        Assert.Equal("/settings?place=teach", cut.Find(".dp-ar--settings").GetAttribute("href"));
    }

    // D52-N13 layer 4: «Усе про навчання» is the second level — its rows replace the tiles, «‹» brings them back; «Дисципліни», a category with no row in the list, is under «Налаштування».
    [Fact]
    public void MenuBoard_Learning_ShowsItsTiles_AndItsRowsOnlyOnTheSecondLevel()
    {
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-row .dp-pl")));
        cut.FindAll(".dp-row .dp-pl").First().Click();
        Assert.Contains("/practitioners", cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").Select(a => a.GetAttribute("href")));
        Assert.Empty(cut.FindAll(".dp-ar"));
        cut.Find("section[aria-labelledby='dp-h-learning'] button[data-testid='menu-all-about']").Click();
        Assert.Equal("/me/teachers", cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").First().GetAttribute("href"));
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
        StudentChecklistIs(read ? StudentChecklist(email: "maria@example.com") : null);

        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning']")));
        Assert.Empty(cut.FindAll("[data-testid=menu-profile-count]"));
    }

    [Fact]
    public void MenuBoard_Teaching_ShowsTheVisibilityCount_AndItOpensTheTeachersVisibilityChecklist()
    {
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
        var on = new List<FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag>();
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

    // «Мої абонементи» (MenuPlacesTeachAll, #12666): after «Плани навчання» for a teacher with no space, never a tile, only with Release.Memberships.TeacherSales.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuBoard_Teaching_MyMembershipsRow_FollowsThePlans_OnlyWithTheTeacherSalesFlag(bool flagOn)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate([FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.MembershipsTeacherSales])
            : new OnlyReleaseFlagGate([]));
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] button.dp-pill")));
        Assert.DoesNotContain(cut.FindAll("a.dp-tile"), a => a.GetAttribute("href") == "/practitioner/packages");
        cut.Find("section[aria-labelledby='dp-h-teaching'] button.dp-pill").Click();

        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToList();
        var plans = hrefs.IndexOf("/practitioner/learning-paths");
        Assert.True(plans >= 0);
        if (flagOn)
            Assert.Equal("/practitioner/packages", hrefs[plans + 1]);
        else
            Assert.DoesNotContain("/practitioner/packages", hrefs);
    }

    // «Мої абонементи» (MenuPlacesTeachAll, #12666): a teacher's own abonements are for one with no space; a teacher with a space sells the space's.
    [Fact]
    public void MenuBoard_Teaching_MyMembershipsRow_IsOnlyForATeacherWithoutASpace_AndNeverATile()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate([FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.MembershipsTeacherSales]));
        GivenSpaceNamed("Простір Дихання");
        GivenPractitionerProfile(has: true);
        var person = PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена"));
        // the owner of a space who also teaches: every policy allowed, so both the space and «Викладання» are held
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck>(sp => new FlowOS.Web.Security.ClientPermissionCheck(sp.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationService>()));
        var cut = Render(person);

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".dp-row .dp-pl").Count));        // «Навчання», «Викладання», the space and «+»
        cut.FindAll(".dp-row .dp-pl")[1].Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] button.dp-pill")));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-space-role"));        // the person owns a space: no «простору ще немає»
        Assert.DoesNotContain(cut.FindAll("a.dp-tile"), a => a.GetAttribute("href") == "/practitioner/packages");
        cut.Find("section[aria-labelledby='dp-h-teaching'] button.dp-pill").Click();

        var hrefs = cut.FindAll(".dp-all .dp-ar:not(.dp-ar--settings)").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Contains("/practitioner/learning-paths", hrefs);                                     // the positive half: the group is drawn
        Assert.DoesNotContain("/practitioner/packages", hrefs);
    }

    // «Попит поруч» (MenuPlacesTeachAllDemand, D52-X63e; #12375): after the collaboration row of «Усе про викладання», never a tile, only with the seek flag.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuBoard_Teaching_DemandNearbyRow_FollowsCollaboration_OnlyWithTheSeekFlag(bool seekOn)
    {
        var on = new List<FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag>();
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
        var cut = Render(PersonIn(null, PersonSurface("Марія Бондар"), "maria@example.com"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        var learnHrefs = cut.FindAll(".dp-places .dp-tile").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Equal(["/me/feed?group=favorites", "/practitioners"], learnHrefs.Take(2));                  // the priority list: «Обране», «Знайти заняття», then what the person holds
        Assert.InRange(learnHrefs.Length, 2, MenuTileRules.TilesPerPlace);
        cut.Find(".dp-places button[data-testid='menu-all-about']").Click();
        Assert.Equal("/me/teachers", cut.FindAll(".dp-places .dp-all .dp-ar").First().GetAttribute("href"));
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
        var cut = Render(PersonIn(null, PersonSurface("Марія Бондар"), "maria@example.com", confirmed: false));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Equal("Марія Бондар", cut.Find(".dp-name").TextContent.Trim());
        Assert.Empty(cut.FindAll(".dp-mail"));
    }

    [Fact]
    public void Panel_APhoto_ReplacesTheDashedFrame_AndALink_TheEmail()
    {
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
        GivenPractitionerProfile(has: false);
        var cut = Render(PersonIn(null, PersonSurface("Марія Бондар"), "maria@example.com"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-name")));
        Assert.Empty(cut.FindAll("a.dp-who"));
    }

    // #9026 — a link of the panel is already navigating, so the host must hear "navigate", not "close": its close path rewrites the address (it takes `?menu=` off), and that rewrite overruled the link.
    [Fact]
    public void Panel_ALink_RaisesOnNavigate_NotOnClose_AndTheScrimStillRaisesOnClose()
    {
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
        GivenSpaceNamed("Простір Дихання");
        GivenFacts(new(null, null, [], 0, LetsHalls: true));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.Contains("/me/feed?group=host-leases", cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Select(a => a.GetAttribute("href"))));
        Assert.InRange(cut.FindAll("section[aria-labelledby='dp-h-spaces'] .dp-tile").Count - 1, 1, MenuTileRules.TilesPerPlace);
    }

    [Fact]
    public void Tiles_ASpaceThatDoesNotLetItsHalls_HasNoRentalRequestsTile()
    {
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
        var cut = Render(PersonIn(null, PersonSurface("Олена Коваль"), personRequested: true));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.Contains("dp--me", cut.Find(".dp").ClassList);
        Assert.Contains("ls-sheet--me", cut.Find("section.ls-sheet").ClassList);   // #9566 — the sheet itself says so, for the tablet band's panel
    }

    [Fact]
    public void Panel_OpenedWithoutTheRequest_ShowsThePlaces_EvenIfTheAddressStillCarriesIt()
    {
        var parameters = PersonIn(null, PersonSurface("Олена Коваль"));   // registers first: services cannot be added once one has been resolved
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/me/feed?menu=me");
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-card")));
        Assert.DoesNotContain("dp--me", cut.Find(".dp").ClassList);
        Assert.DoesNotContain("ls-sheet--me", cut.Find("section.ls-sheet").ClassList);
    }
}
