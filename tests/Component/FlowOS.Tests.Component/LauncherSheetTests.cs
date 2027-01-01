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
    public void MenuBoard_ATeacherWithAProfile_SeesTheCardAndTheGroups_AndTheCreateDoorUnderPlus()
    {
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));   // no tenant: a teacher with no space of their own

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        Assert.Equal("/practitioner/schedule", cut.Find("section[aria-labelledby='dp-h-teaching'] a.dp-tile").GetAttribute("href"));   // the fact card is the one tile
        Assert.Equal(["students", "collaborations", "halls", "payouts", "content"], TileKeys(cut));
        var shared = Shared();
        Assert.Equal([shared["Menu.MyStudents"].Value, shared["Menu.D.TileCollaboration"].Value, shared["Menu.D.GroupHalls"].Value, shared["Menu.D.TilePayouts"].Value, shared["Menu.D.GroupContent"].Value],
            cut.FindAll("[data-tile] .dp-t-name").Select(h => h.TextContent.Trim()).ToArray());
        Assert.Equal(["/practitioner/overview", "/practitioner/schedule", "/practitioner/students", "/practitioner/collaborations", "/practitioner/venues", "/practitioner/find-space",
            "/me/feed?group=studio-relations&view=leases", "/me/feed?group=payments", "/practitioner/content", "/practitioner/learning-paths"], PlaceHrefs(cut));
        Assert.Equal("/admin/schedule/new", cut.Find("a.dp-create").GetAttribute("href"));
        Assert.Equal("/settings?place=teach", cut.Find("a.dp-gear").GetAttribute("href"));
        AssertSettingsKeyIsTheRaisedGear(cut);
        Assert.Empty(cut.FindAll("a.dp-start"));                              // the doors live under «+», not in the place
        cut.FindAll(".dp-row .dp-pl").Last().Click();
        Assert.Equal(["/onboarding/host"], cut.FindAll("a.dp-start").Select(a => a.GetAttribute("href")!).ToArray());   // «Стати викладачем» is not offered to one who teaches
    }

    // #10048 — the menu reports «workspace_tile_open» like the phone grid (#6275): every row carries the event, its facet and its tile.
    [Fact]
    public void MenuBoard_PlaceRows_CarryTheTrackingAttributes_WithTheirFacet()
    {
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        cut.Find("[data-tile='halls']").Click();
        var rows = cut.FindAll("a.dp-ar, .dp-pills a");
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

    // Board MenuPlacesSpace: «Гроші» starts closed and its head says how many wait; opened, the number stands on the row of «Оплати».
    [Fact]
    public void MenuBoard_TheSpaceMoneyTile_CarriesTheCount_AndShowsItOnTheRowWhenOpened()
    {
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);   // registers its own store — the counted one goes AFTER it, the last registration wins
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore(new Dictionary<string, int?> { [FeedGroupPolicy.PaymentsId] = 2 }));
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.Equal("2", cut.Find("[data-tile='money'] .dp-t-n").TextContent.Trim()));
        Assert.Empty(cut.FindAll("a.dp-ar"));
        cut.Find("button[data-tile='money']").Click();

        Assert.Equal("2", cut.Find("a.dp-ar[href='/me/feed?group=payments'] .dp-ar-n").TextContent.Trim());
    }

    // Board MenuPlacesSpace (D52-N20): the space is one list — Розклад / Люди / Гроші / Вміст, then «Налаштування».
    [Fact]
    public void MenuBoard_ASpace_ShowsItsTiles_AndAnOpenedTileLeadsBack()
    {
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile]")));
        Assert.Equal(["students", "leaders", "requests", "money", "content", "premises"], TileKeys(cut));
        Assert.Equal("/admin/schedule/new", cut.Find("a.dp-create").GetAttribute("href"));
        var hrefs = PlaceHrefs(cut);
        Assert.Contains("/me/feed?group=clients", hrefs);                                                  // #9300: «Учні»
        Assert.Contains("/practitioner/instructors", hrefs);                                               // «Ведучі», the page of the boards Leaders* (#9444)
        Assert.DoesNotContain("/me/feed?group=collaboration-requests", hrefs);
        Assert.Contains("/me/feed?group=payments", hrefs);
        Assert.Contains("/me/feed?group=payments&paylink=true", hrefs);                                    // «Каса» (#10670)
        Assert.Contains("/admin/schedule/import", hrefs);
        Assert.Contains("/admin/shop/products", hrefs);
        Assert.Contains("/admin/content", hrefs);
        Assert.Contains("/admin/learning-paths", hrefs);
        Assert.Contains("/me/feed?group=studio&view=halls", hrefs);                                        // «Приміщення»
        Assert.Equal("/settings?place=space", cut.Find("a.dp-gear").GetAttribute("href"));
        AssertSettingsKeyIsTheRaisedGear(cut);

        cut.Find("button[data-tile='money']").Click();
        Assert.Equal(Shared()["Menu.D.GroupMoney"].Value, cut.Find("#dp-h-tile").FirstChild!.TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-tile]"));
        cut.Find(".dp-back").Click();
        Assert.Equal(6, cut.FindAll("[data-tile]").Count);

        cut.Find("button[data-tile='money']").Click();
        cut.FindAll(".dp-row .dp-pl").First().Click();                                                     // another place: its own tiles, nothing of the space
        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile"));
        Assert.Empty(cut.FindAll("a.dp-ar"));
        cut.FindAll(".dp-row .dp-pl")[^2].Click();
        Assert.Equal(6, cut.FindAll("[data-tile]").Count);                                                 // coming back shows the tiles, not the one that was open
    }

    // «Нагороди» (D52-X45, #6274): a row after «Ведучі» in «Люди» behind the release flag.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MenuBoard_ASpace_HasTheRewardsRow_OnlyWhenTheFlagIsOn(bool flagOn)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.GamificationOwnerRules)
            : new OffReleaseFlagGate());
        GivenSpaceNamed("Простір Дихання");
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        ViewAs(AppFacet.Host);
        var cut = Render(parameters);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile]")));
        var hrefs = PlaceHrefs(cut);
        Assert.Contains("/me/feed?group=clients", hrefs);
        if (flagOn)
            Assert.Contains("/admin/gamification", hrefs);
        else
            Assert.DoesNotContain("/admin/gamification", hrefs);
    }

    // D52-X101 (#12972, boards MenuPlacesLearnFive, DeskMenuPlacesLearnFive): «Навчання» is five items — the tile «Викладачі» and the pills «Абонементи», «Оплати», «Запити», «Налаштування»;
    // «Обране», «Знайти заняття», «Запропонувати» and the second level «Усе про навчання» are gone (their door is «Викладачі»).
    [Fact]
    public void MenuBoard_Learning_IsFiveItems_AndHasNoSecondLevel()
    {
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-row .dp-pl")));
        cut.FindAll(".dp-row .dp-pl").First().Click();
        Assert.Equal(["/me/teachers", "/me/memberships", "/me/payments", "/me/settings/disciplines"], cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").Select(a => a.GetAttribute("href")));
        Assert.Equal("Teachers", cut.Find("section[aria-labelledby='dp-h-learning'] .dp-tile").TextContent.Trim());
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] [data-testid='menu-all-about']"));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] [data-testid='menu-propose']"));
        Assert.DoesNotContain("/practitioners", cut.FindAll("section[aria-labelledby='dp-h-learning'] a").Select(a => a.GetAttribute("href")));
        Assert.DoesNotContain("/me/feed?group=favorites", cut.FindAll("section[aria-labelledby='dp-h-learning'] a").Select(a => a.GetAttribute("href")));
    }

    // Board MenuPlacesLearnTiles (D52-X102): every item of «Навчання» is a tile with the small glyph; there are no pills and no «Налаштування».
    [Fact]
    public void MenuBoard_Learning_DrawsFiveTilesWithGlyphs_AndNoPillsAndNoSettings()
    {
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile")));
        Assert.All(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile svg"), g => Assert.Equal("24", g.GetAttribute("width")));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-pill"));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] [data-testid='menu-learn-settings']"));
        Assert.Equal("/me/payments", cut.Find("section[aria-labelledby='dp-h-learning'] [data-testid='menu-my-payments']").GetAttribute("href"));
        Assert.Equal("/me/settings/disciplines", cut.Find("section[aria-labelledby='dp-h-learning'] [data-testid='menu-my-disciplines']").GetAttribute("href"));
    }

    // «Запити» (MenuPlacesLearnTiles, #12147): a tile between «Оплати» and «Дисципліни», only with Release.Relationships.Seek on — the flag off is the control that the tile comes from the flag.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuBoard_Learning_RequestsTile_FollowsPayments_OnlyWithTheSeekFlag(bool seekOn)
    {
        var on = new List<FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag>();
        if (seekOn)
            on.Add(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate([.. on]));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile")));

        var testIds = cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").Select(a => a.GetAttribute("data-testid")).ToList();
        if (seekOn)
        {
            Assert.Equal(["menu-teachers", "menu-my-memberships", "menu-my-payments", "menu-my-requests", "menu-my-disciplines"], testIds);
            Assert.Equal("/me/requests", cut.Find("section[aria-labelledby='dp-h-learning'] [data-testid='menu-my-requests']").GetAttribute("href"));
        }
        else
            Assert.Equal(["menu-teachers", "menu-my-memberships", "menu-my-payments", "menu-my-disciplines"], testIds);
    }

    // «Мої абонементи» (#12666): after «Плани навчання» for a teacher with no space, only with Release.Memberships.TeacherSales.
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile]")));
        var hrefs = PlaceHrefs(cut).ToList();
        var payments = hrefs.IndexOf("/me/feed?group=payments");
        Assert.True(payments >= 0);
        if (flagOn)
            Assert.Equal("/practitioner/packages", hrefs[payments + 1]);   // «Мої абонементи» stands in the tile «Виплати»
        else
            Assert.DoesNotContain("/practitioner/packages", hrefs);
    }

    // «Мої абонементи» (MenuPlacesTeachAll, #12666): a teacher's own abonements are for one with no space; a teacher with a space sells the space's.
    [Fact]
    public void MenuBoard_Teaching_MyMembershipsRow_IsOnlyForATeacherWithoutASpace()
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
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#dp-h-teaching")));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-teaching'] .dp-space-role"));        // the person owns a space: no «простору ще немає»
        var hrefs = PlaceHrefs(cut);
        Assert.Contains("/practitioner/learning-paths", hrefs);                                     // the positive half: the group is drawn
        Assert.DoesNotContain("/practitioner/packages", hrefs);
    }

    // «Попит поруч» (MenuPlacesTeachAllDemand, D52-X63e; #12375): after the collaboration row of «Викладання», only with the seek flag.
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile]")));
        var hrefs = PlaceHrefs(cut);
        Assert.Contains("/practitioner/collaborations", hrefs);
        if (seekOn)
            Assert.Equal("/practitioner/demand", hrefs[^1]);
        else
            Assert.DoesNotContain("/practitioner/demand", hrefs);
    }

    [Fact]
    public void MenuBoard_Learning_HasNoCountOnItsTilesOrRows()
    {
        var cut = Render(Student());

        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile"));   // the positive half
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-t-n"));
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
        Assert.Equal(["/me/teachers", "/me/memberships", "/me/payments", "/me/settings/disciplines"], cut.FindAll(".dp-places .dp-tile").Select(a => a.GetAttribute("href")!));   // the tiles of «Навчання» (D52-X102)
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
    public void Panel_ASpaceOwner_SeesTheSpaceTiles_AndTheDoorsUnderPlus()
    {
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена Коваль")));

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".dp-pl-mark--space + .dp-pl-lb").TextContent.Trim()));
        Assert.Empty(cut.FindAll("a.dp-space-set"));
        Assert.Single(cut.FindAll(".dp-row .dp-row-sep + .dp-pl.is-on"));                      // the space stands after the rule of the row
        Assert.Contains("/me/feed?group=payments", PlaceHrefs(cut));
        Assert.Equal("/settings?place=space", cut.Find("a.dp-gear").GetAttribute("href"));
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

    // #11641: with requests waiting the row leads to them — the space's «Зали», where each has «Підтвердити» — and counts them (D52-N7: a count only on an action).
    [Theory]
    [InlineData(2, "/me/feed?group=studio&view=halls")]
    [InlineData(0, "/me/feed?group=host-leases")]
    public void Rows_TheRentalRequestsRow_CountsTheRequestsWaitingForTheSpace(int waiting, string href)
    {
        GivenSpaceNamed("Простір Дихання");
        GivenFacts(new(null, null, [], 0, LetsHalls: true, Rents: false, RentalRequests: waiting));
        var cut = Render(PersonIn(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host, PersonSurface("Олена")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile='requests']")));
        Assert.Equal(waiting > 0 ? "2" : null, cut.Find("[data-tile='requests']").QuerySelector(".dp-t-n")?.TextContent.Trim());
        cut.Find("button[data-tile='requests']").Click();
        var count = cut.Find($"a.dp-ar[href='{href}']").QuerySelector(".dp-ar-n");
        Assert.Equal(waiting > 0 ? waiting.ToString(System.Globalization.CultureInfo.InvariantCulture) : null, count?.TextContent.Trim());
    }

    // D52-N20: while a person types, the card gives way to the rows that match, each under its group — a closed group opens for them.
    [Fact]
    public void Search_ShowsTheMatchingRowsUnderTheirTile_AndGivesTheTilesBackWhenCleared()
    {
        GivenSpaceNamed("Простір Дихання");
        ViewAs(AppFacet.Host);
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile]")));
        var shared = Shared();
        var wanted = shared["Menu.D.Checkout"].Value;

        cut.Find(".ms-in").Input(wanted.ToUpperInvariant());

        Assert.Equal("/me/feed?group=payments&paylink=true", Assert.Single(RowHrefs(cut)));
        Assert.Equal(shared["Menu.D.GroupMoney"].Value, Assert.Single(cut.FindAll(".dp-g-h")).TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-tile]"));
        Assert.Empty(cut.FindAll("section[aria-labelledby='dp-h-spaces']"));
        Assert.Empty(cut.FindAll(".ms-panel"));                                              // the suggestions give way to the menu's own rows

        cut.Find(".ms-in").Input(string.Empty);

        Assert.NotEmpty(cut.FindAll("section[aria-labelledby='dp-h-spaces'] [data-tile]"));
        Assert.Empty(cut.FindAll("a.dp-ar"));
    }

    // A closed sheet draws no search field, so the next opening starts with the whole list again.
    [Fact]
    public void Search_IsForgotten_WhenTheSheetCloses()
    {
        GivenSpaceNamed("Простір Дихання");
        var cut = Render(TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-tile]")));
        cut.Find(".ms-in").Input(Shared()["Menu.D.Checkout"].Value);
        Assert.Empty(cut.FindAll("[data-tile]"));
        var sheet = cut.FindComponent<LauncherSheet>();

        sheet.Render(p => p.Add(s => s.Warm, true));
        sheet.Render(p => p.Add(s => s.Warm, false));

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("[data-tile]").Count));
    }

    // #13537 (D52-N21): the place picked in the row is still picked when the menu is opened again on a page of no place.
    [Fact]
    public void ThePickedPlace_StaysPicked_WhenTheMenuIsOpenedAgain()
    {
        GivenSpaceNamed("Простір Дихання");
        ViewAs(AppFacet.Host);
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        var first = Render(parameters);
        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll("#dp-h-spaces")));
        first.FindAll(".dp-row .dp-pl").First().Click();

        var second = Render(parameters);

        second.WaitForAssertion(() => Assert.NotEmpty(second.FindAll("#dp-h-learning")));
        Assert.Empty(second.FindAll("#dp-h-spaces"));
    }

    private Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource> Shared() =>
        Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>();

    private static string[] TileKeys<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent => [.. cut.FindAll("[data-tile]").Select(t => t.GetAttribute("data-tile")!)];

    // Every page a place leads to: its pills, its one-page tiles and the rows of every tile that opens.
    private static string[] PlaceHrefs<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent
    {
        List<string> hrefs = [.. cut.FindAll(".dp-pills a").Select(a => a.GetAttribute("href")!)];
        foreach (var key in TileKeys(cut))
        {
            var tile = cut.Find($"[data-tile='{key}']");
            if (tile.GetAttribute("href") is { } only)
            {
                hrefs.Add(only);
                continue;
            }

            tile.Click();
            hrefs.AddRange(RowHrefs(cut));
            cut.Find(".dp-back").Click();
        }

        return [.. hrefs];
    }

    private static string[] RowHrefs<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent => [.. cut.FindAll("a.dp-ar").Select(a => a.GetAttribute("href")!)];

    // Board MenuPlacesRenter: a teacher with no space who rents gets «Оренда» with the number of charges due.
    [Fact]
    public void Rows_ATeacherWhoRents_HasTheRentRowWithItsDueCount()
    {
        GivenPractitionerProfile(has: true);
        ViewAs(AppFacet.Teacher);                                             // #12009: the place is the role's
        GivenFacts(new(null, new("Вечірня віньяса", PinClockAt(new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero)).AddHours(3), new DateTimeOffset(2026, 11, 2, 14, 0, 0, TimeSpan.Zero), "Світлий зал"), [], RentDue: 1, LetsHalls: false, Rents: true));
        var cut = Render(PersonIn(null, PersonSurface("Марія")));

        cut.WaitForAssertion(() => Assert.Equal("Вечірня віньяса", cut.Find("section[aria-labelledby='dp-h-teaching'] .dp-tile--wide .dp-t-title").TextContent.Trim()));
        Assert.Matches(@"· .*\d{1,2}:\d{2}", cut.Find(".dp-tile--wide .dp-t-eyebrow").TextContent);
        Assert.Equal("1", cut.Find("[data-tile='halls'] .dp-t-n").TextContent.Trim());
        cut.Find("button[data-tile='halls']").Click();
        Assert.Equal("1", cut.Find("a.dp-ar[href$='view=leases'] .dp-ar-n").TextContent.Trim());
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
            var tiles = cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").Select(p => p.GetAttribute("data-testid")).ToList();
            Assert.Equal("menu-my-memberships", tiles[1]);
        });
    }

    // D52-X102: the tiles of «Навчання» in the board's order — «Викладачі», «Абонементи», «Оплати», «Дисципліни» (and «Запити» behind its flag, tested above).
    [Fact]
    public void TheLearningPlace_HasTheTilesOfTheBoard_InOrder()
    {
        GivenFacts(new(null, null, [], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() =>
        {
            var tiles = cut.FindAll("section[aria-labelledby='dp-h-learning'] .dp-tile").ToList();
            Assert.Equal(["menu-teachers", "menu-my-memberships", "menu-my-payments", "menu-my-disciplines"], tiles.Select(p => p.GetAttribute("data-testid")));
            Assert.Equal(["Teachers", "Memberships", "Payments", "Disciplines"], tiles.Select(p => p.TextContent.Trim()));
        });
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

    // #13924, boards MenuPlacesLearnLevels and MenuPlacesLearnHours: the level's name over three segments, the person's own one half full; the hours of the goal over one bar.
    [Fact]
    public void Tiles_APlanByLevels_NamesTheLevel_AndHalfFillsItsSegment()
    {
        GivenFacts(new(null, null, [new("Скрипка", null, 1, 3, Guid.NewGuid(), "Levels", "Базовий")], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-tile--wide .dp-bar")));
        Assert.EndsWith("· Базовий", cut.Find(".dp-tile--wide .dp-t-eyebrow").TextContent.Trim());
        Assert.Equal(["is-on", "is-now", ""], cut.FindAll(".dp-tile--wide .dp-bar > i").Select(i => i.ClassName ?? ""));
    }

    [Fact]
    public void Tiles_APlanByHours_SaysTheHours_OverOneBar()
    {
        GivenFacts(new(null, null, [new("Медитація", null, 750, 2400, Guid.NewGuid(), "Hours")], 0, false));
        var cut = Render(Student());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dp-tile--wide .dp-bar")));
        Assert.EndsWith("· 12 of 40 h", cut.Find(".dp-tile--wide .dp-t-eyebrow").TextContent.Trim());
        Assert.Equal("750", cut.Find(".dp-tile--wide progress.dp-bar--solid").GetAttribute("value"));
        Assert.Empty(cut.FindAll(".dp-tile--wide .dp-bar > i"));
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
        // The ids of the event handlers are the renderer's own and are not markup.
        string Right() => System.Text.RegularExpressions.Regex.Replace(cut.Find(".dp-me").InnerHtml, "blazor:[a-z]+=\"[0-9]+\"", string.Empty);
        var right = Right();
        var places = cut.FindAll(".dp-row .dp-pl");
        Assert.Equal(4, places.Count);                                       // «Навчання» · «Викладання» · the space · «+»

        for (var i = 0; i < places.Count; i++)
        {
            cut.FindAll(".dp-row .dp-pl")[i].Click();

            Assert.Equal(address, nav.Uri);
            Assert.Equal(right, Right());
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

    // #12980, boards MeStudentNoName / DeskMenuStudentNoName: a person with no name is asked for it where the name would be.
    [Fact]
    public void Plate_APersonWithNoName_IsAskedForIt_WithALineToTheNameField()
    {
        var cut = Render(PersonIn(null, PersonSurface("Марія") with { DisplayName = "" }, "maria@example.com", personRequested: true));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='menu-name-missing']")));
        var line = cut.Find("[data-testid='menu-name-missing']");
        Assert.Equal("/settings?active=profile", line.GetAttribute("href"));
        Assert.Equal("Specify your name", cut.Find(".dp-name--missing").TextContent.Trim());
        Assert.Equal("Specify your name: open the profile in settings", line.GetAttribute("aria-label"));
        Assert.Equal("maria@example.com", cut.Find(".dp-mail").TextContent.Trim());
    }

    [Theory]
    [InlineData("Олена Коваль")]
    [InlineData("Марія")]
    public void Plate_APersonWithAName_NeverSeesTheWarning(string name)
    {
        var cut = Render(PersonIn(null, PersonSurface(name), personRequested: true));

        cut.WaitForAssertion(() => Assert.Equal(name, cut.Find(".dp-name").TextContent.Trim()));
        Assert.Empty(cut.FindAll("[data-testid='menu-name-missing']"));
        Assert.Empty(cut.FindAll(".dp-name--missing"));
    }

    [Fact]
    public void Plate_ABlankName_CountsAsNoName()
    {
        var cut = Render(PersonIn(null, PersonSurface("Марія") with { DisplayName = "   " }, personRequested: true));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='menu-name-missing']")));
    }

    // #13796 (D52-K2, D52-N21): the raised round key with the toothed gear; the flat rays read as a sun.
    private static void AssertSettingsKeyIsTheRaisedGear<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent
    {
        var key = cut.Find("a.dp-gear");
        Assert.True(key.ClassList.Contains("dp-btn"));
        Assert.StartsWith("M12,2 L13,5", key.QuerySelector("svg path")!.GetAttribute("d"));
    }
}
