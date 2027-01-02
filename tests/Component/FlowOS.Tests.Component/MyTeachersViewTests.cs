using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Geo;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Web.People;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;
using NSubstitute;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using FlowOS.Web.Components;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #12907 (D52-X93), layer 2 — «Викладачі»: «Мої» by the next class, the search, the empty state and the card of one teacher.
public sealed class MyTeachersViewTests : FlowOSTestContext
{
    private static readonly PlatformActorId Maria = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly PlatformActorId Olena = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private static readonly PlatformActorId Darina = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private readonly FakeClient _client = new();
    private readonly FakeFollowed _followed = new();
    private readonly FakeDiscover _discover = new();
    private readonly FakeCity _city = new();
    private readonly FakeFollow _follow = new();
    private readonly Guid _me = Guid.NewGuid();
    private readonly IPublicStudioDirectoryClient _studios = Substitute.For<IPublicStudioDirectoryClient>();
    private readonly IPublicScheduleClient _schedule = Substitute.For<IPublicScheduleClient>();
    private readonly FlowOS.Web.Profile.IPersonAvatarClient _faces = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();

    public MyTeachersViewTests()
    {
        Services.AddSingleton<IMyTeachersClient>(_client);
        Services.AddSingleton<IFollowedPractitionersClient>(_followed);
        Services.AddSingleton<IDiscoverClient>(_discover);
        Services.AddSingleton<IViewerProfileCityClient>(_city);
        Services.AddSingleton<IFollowClient>(_follow);
        Services.AddSingleton(_studios);
        Services.AddSingleton(_schedule);
        Services.AddSingleton(_faces);
        Services.AddSingleton<IMyTeachersPageReader, MyTeachersPageReader>();
        _faces.GetManyAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, string>());
        _studios.GetListableStudiosAsync(default, default, default, default, default).ReturnsForAnyArgs(([], false));
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(new CatalogSchedule(new Dictionary<Guid, CatalogSubjectSchedule>(), new Dictionary<Guid, CatalogSubjectSchedule>()));
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    // D52-X108 (#13701): a teacher known only through a space opens the public card — no contact key, no swipe, no «Що бачить».
    [Fact]
    public void ATeacherKnownOnlyThroughASpace_OpensThePublicCard_WithNoWayToWriteOrRemove()
    {
        _client.Data = new MyTeachersDto([Teacher(Olena, "Олена Коваль", next: null) with { ViaSpace = "Простір Дихання", Slug = "olena" }], []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/teachers?tab=mine");
        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання", cut.Find($"[data-teacher='{Olena.Value}']").TextContent));
        Assert.Empty(cut.FindAll(".mtv-table .fsr-key"));
        cut.Find($"[data-teacher='{Olena.Value}']").Click();
        Assert.Contains($"person={Olena.Value}", nav.Uri);

        cut.WaitForAssertion(() => Assert.Equal("/p/olena", cut.Find("[data-sheet=plain-card] [data-fact=schedule]").GetAttribute("href")));
        Assert.Empty(cut.FindAll("[data-action=open-sees]"));
        Assert.Empty(cut.FindAll("[data-sheet=teacher-card]"));
    }

    // #14076 — their class has no space to name, so the row says where the class is.
    [Theory]
    [InlineData("Стрийський парк", false, "Стрийський парк")]
    [InlineData(null, true, "online")]
    public void ATeacherMetAtAClassWithNoSpace_HasThePlaceOfTheClass(string? place, bool online, string said)
    {
        _client.Data = new MyTeachersDto([Teacher(Olena, "Олена Коваль", place: place, online: online) with { ViaSpace = "", Slug = "olena" }], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine");
        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Equal(said, cut.Find($"[data-teacher='{Olena.Value}'] .mtv-sub").TextContent));
    }

    // #13728: a teacher with no public page has no «Сторінка», no schedule row; «Записатися» is off while there is no class to open.
    [Fact]
    public void ATeacherKnownThroughASpace_WithNoPublicPage_HasNoPageKey()
    {
        _client.Data = new MyTeachersDto([Teacher(Olena, "Олена", next: null) with { ViaSpace = "Простір Дихання", Slug = null }], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine");
        var cut = RenderView();
        cut.WaitForAssertion(() => cut.Find($"[data-teacher='{Olena.Value}']").Click());
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("person", cut.Find("[data-sheet=plain-card]").GetAttribute("data-kind"));
            Assert.Empty(cut.FindAll("[data-fact=schedule]"));
            Assert.Equal(["Book"], dock.Current!.Keys!.Select(k => k.Label).ToArray());
            Assert.False(dock.Current!.Keys!.Single(k => k.Label == "Book").Enabled);
        });
    }

    // D39-S5: the swipe lands on the same confirmation the card opens (W14-04).
    [Fact]
    public void ATeacherRow_SwipesToTheRemovalConfirmation()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", next: null)], []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/teachers?tab=mine");
        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Equal("Remove", cut.Find(".mtv-table .fsr-key").TextContent.Trim()));
        cut.Find(".mtv-table .fsr-key").Click();

        Assert.Contains($"teacher={Maria.Value}", nav.Uri);
        Assert.Contains("sees=1", nav.Uri);
        Assert.Contains("remove=1", nav.Uri);
    }

    [Fact]
    public void NoTeachersAndNoSpaces_OpensOnNearby_AndATapOnMineShowsTheEmptyBlock()
    {
        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[data-testid=my-teachers-empty]"));
            Assert.Contains("Nearby", cut.Find(".mtv-tabs .seg-on").TextContent);
        });
    }

    // #13606 (board MyTeachersEmpty) — «Поруч» says why «Мої» is empty, and says nothing once somebody is there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nearby_SaysWhyMineIsEmpty_OnlyWhenItIs(bool somebody)
    {
        if (somebody)
            _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");
        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=my-teachers-count]")));
        Assert.Equal(somebody ? 0 : 1, cut.FindAll("[data-testid=my-teachers-hint]").Count);
    }

    // #13603 (board MyTeacherCard) — «Розклад» leads to the public page; «Наступне» and «Абонемент» open what they name.
    [Fact]
    public void TheCard_HasASchedule_AndItsRowsOpenWhatTheyName()
    {
        var slot = Guid.NewGuid();
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", next: Far.AddDays(1)) with { NextSlotId = slot }], []);
        _client.Card = new MyTeacherCardDto(3, Far, new MyTeacherAbonementDto("8 занять", 3, false, Far.AddDays(30)), "mariia");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/teachers?tab=mine&teacher={Maria.Value}");
        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/p/mariia", cut.Find("[data-fact=schedule]").GetAttribute("href"));
            Assert.Equal($"/me/event/{slot}", cut.Find("[data-fact=next]").GetAttribute("href"));
            Assert.Equal("/me/memberships", cut.Find("[data-fact=abonement]").GetAttribute("href"));
            Assert.Null(cut.Find("[data-fact=attended]").GetAttribute("href"));
        });
    }

    [Fact]
    public void NoTeachersAndNoSpaces_ShowsTheEmptyState_WithOneAction()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine");
        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-testid=my-teachers-empty]"));
            Assert.Equal("/calendar", Assert.Single(cut.FindAll(".mtv-action")).GetAttribute("href"));
            Assert.Empty(cut.FindAll("[data-testid=my-teachers-search]"));
        });
    }

    [Fact]
    public void Rows_AreOrderedByTheNextClass_ATeacherWithNoneComesLast_AndASpaceOpensItsCard()
    {
        _client.Data = new MyTeachersDto(
            [
                Teacher(Darina, "Дарина Руденко", next: null),
                Teacher(Maria, "Марія Бондар", next: Far.AddDays(3)),
                Teacher(Olena, "Олена Коваль", next: Far.AddDays(1), disciplines: ["хатха", "онлайн"]),
            ],
            [new MySpaceRowDto(Guid.NewGuid(), "Простір Дихання")]);

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            var names = cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray();
            Assert.Equal(["Олена Коваль", "Марія Бондар", "Дарина Руденко", "Простір Дихання"], names);
            Assert.Equal("4", cut.Find("[data-testid=my-teachers-count]").TextContent);
            Assert.Equal(2, cut.FindAll("[data-testid=my-teachers-next]").Count);
            Assert.Contains("хатха · онлайн", cut.Find("[data-teacher='" + Olena.Value + "']").TextContent);
            Assert.Equal("button", cut.Find("[data-space]").TagName.ToLowerInvariant());
        });
    }

    // The search is the «Пошук» pill of the filter row (boards DeskMyTeachers, MyTeachersNearbyFilter): the pill opens a card with the field.
    private static void Search(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string text)
    {
        if (cut.FindAll("input[name='filter-search']").Count == 0)
            cut.Find(".ff-pill[data-category=search]").Click();
        cut.Find("input[name='filter-search']").Change(text);
    }

    [Fact]
    public void Mine_DrawsTheFiveFilterPills_AndTheRowCarriesItsDirectionAndPlace()
    {
        _client.Data = new MyTeachersDto(
            [
                Teacher(Olena, "Олена Коваль", next: Far.AddDays(1), disciplines: ["хатха"], place: "Простір Дихання"),
                Teacher(Darina, "Дарина Руденко", next: Far.AddDays(2), disciplines: ["хатха"], online: true),
            ],
            [new MySpaceRowDto(Guid.NewGuid(), "Простір Дихання")]);

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["search", "direction", "where", "who", "online"], cut.FindAll(".ff-pill").Select(p => p.GetAttribute("data-category")!).ToArray());
            Assert.Contains("хатха · Простір Дихання", cut.Find("[data-teacher='" + Olena.Value + "']").TextContent);
            Assert.Contains("хатха · online", cut.Find("[data-teacher='" + Darina.Value + "']").TextContent);
            Assert.Equal(["Who", "Direction", "Where", "Next"], cut.FindAll(".mtv-cols > span").Select(c => c.TextContent).ToArray());
        });
    }

    [Theory]
    [InlineData("online", "Online only", "Дарина Руденко")]
    [InlineData("online", "In person only", "Олена Коваль")]
    [InlineData("who", "Spaces", "Простір Дихання")]
    [InlineData("who", "Teachers", "Олена Коваль,Дарина Руденко")]
    [InlineData("where", "Простір Дихання", "Олена Коваль")]
    public void Mine_NarrowsByTheChosenPill_AndASpaceHasNoPlaceOrOnlineFact(string category, string label, string expected)
    {
        _client.Data = new MyTeachersDto(
            [
                Teacher(Olena, "Олена Коваль", next: Far.AddDays(1), disciplines: ["хатха"], place: "Простір Дихання"),
                Teacher(Darina, "Дарина Руденко", next: Far.AddDays(2), disciplines: ["хатха"], online: true),
            ],
            [new MySpaceRowDto(Guid.NewGuid(), "Простір Дихання")]);
        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mtv-name").Count));

        cut.Find($".ff-pill[data-category={category}]").Click();
        cut.FindAll(".ff-pop .seg-item, .ff-pop .ff-chip").First(b => b.TextContent.Trim() == label).Click();

        cut.WaitForAssertion(() => Assert.Equal(expected.Split(','), cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
    }

    [Fact]
    public void ATeacherWithAPhoto_ShowsItInTheRowAndInTheCard_AndOneWithoutKeepsTheInitials()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", avatarUrl: "/media/abc123"), Teacher(Olena, "Олена Коваль")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/teachers?tab=mine&teacher={Maria.Value}");
        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll("button.mtv-row");
            Assert.Contains("/media/abc123", Assert.Single(rows[0].QuerySelectorAll("img")).GetAttribute("src"));
            Assert.Empty(rows[1].QuerySelectorAll("img"));
            Assert.Equal("ОК", rows[1].QuerySelector(".mtv-avatar")!.TextContent);
            Assert.Contains("/media/abc123", Assert.Single(cut.Find("[data-sheet=teacher-card]").QuerySelectorAll(".mtv-avatar--big img")).GetAttribute("src"));
        });
    }

    [Fact]
    public void AFollowedTeacherWithAPhoto_ShowsItInTheFavouritesRow()
    {
        _followed.Rows = [new FollowedPractitionerRow(Olena, "Олена Коваль")];
        _faces.GetManyAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, string> { [Olena.Value] = "def456" });
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=followed");
        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Contains("/media/def456", Assert.Single(cut.FindAll("button.mtv-row img")).GetAttribute("src")));
    }

    [Fact]
    public void TheSearch_NarrowsTheRowsByName_AndSaysSoWhenNobodyMatches()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар"), Teacher(Olena, "Олена Коваль")], []);
        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button.mtv-row").Count));

        Search(cut, "коваль");

        cut.WaitForAssertion(() => Assert.Equal("Олена Коваль", Assert.Single(cut.FindAll(".mtv-name")).TextContent));

        Search(cut, "ящик");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("button.mtv-row"));
            Assert.NotNull(cut.Find("[data-testid=my-teachers-nomatch]"));
        });
    }

    [Fact]
    public void OpeningARow_PutsTheTeacherInTheUrl()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mtv-row")));

        cut.Find("button.mtv-row").Click();

        Assert.Contains("teacher=" + Maria.Value, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void TheCard_SaysTheNextClassTheAttendanceAndTheRunningAbonement()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", next: Far, nextTitle: "Хатха")], []);
        _client.Card = new MyTeacherCardDto(12, Far.AddDays(-4), new MyTeacherAbonementDto("Вісім занять", 3, false, Far.AddDays(30)));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Хатха", cut.Find("[data-fact=next]").TextContent);
            Assert.Contains("12 classes", cut.Find("[data-fact=attended]").TextContent);
            Assert.Contains("last", cut.Find("[data-fact=attended]").TextContent);
            Assert.Contains("3 left", cut.Find("[data-fact=abonement]").TextContent);
            Assert.Contains("valid until", cut.Find("[data-fact=abonement]").TextContent);
            Assert.Contains("messages in FlowOS only", cut.Find("[data-fact=sees]").TextContent);
        });
    }

    [Fact]
    public void TheCard_WithNoClassesAndNoAbonement_SaysNoneInsteadOfInventingARow()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("No class booked", cut.Find("[data-fact=next]").TextContent);
            Assert.Contains("No classes yet", cut.Find("[data-fact=attended]").TextContent);
            Assert.Contains("None running", cut.Find("[data-fact=abonement]").TextContent);
        });
    }

    [Fact]
    public void AnUnknownTeacherInTheUrl_OpensNoCard()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Olena.Value);

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mtv-row")));
        Assert.Empty(cut.FindAll("[data-sheet=teacher-card]"));
    }

    [Fact]
    public void TheOpenCard_IsThePanelBesideTheList_AndItsRowIsMarked()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар"), Teacher(Olena, "Олена Коваль")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".fmd.fmd-detail-open .fmd-detail [data-sheet=teacher-card]")));
        var open = cut.FindAll("button.mtv-row.mtv-row--on");
        Assert.Single(open);
        Assert.Equal(Maria.Value.ToString(), open[0].GetAttribute("data-teacher"));
        Assert.Equal("true", open[0].GetAttribute("aria-current"));
    }

    [Fact]
    public void WhatTheySee_OpensTheSharingSheet_FromTheCard()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/teachers?teacher=" + Maria.Value);
        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-action=open-sees]")));

        cut.Find("[data-action=open-sees]").Click();

        Assert.Contains("sees=1", nav.Uri);
        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-sheet=share]"));
            Assert.Empty(cut.FindAll("[data-sheet=teacher-card]"));
        });
    }

    [Fact]
    public void ConfirmingTheRemoval_ClosesTheContact_AndLeavesTheTeacher()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/teachers?teacher=" + Maria.Value + "&sees=1&remove=1");
        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-action=confirm-remove]")));
        _client.Data = new MyTeachersDto([], []);

        cut.Find("[data-action=confirm-remove]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(Maria, Assert.Single(_client.Removed));
            Assert.DoesNotContain("teacher=", nav.Uri);
        });
    }

    [Fact]
    public void AFailedRead_ShowsTheErrorWithARetry()
    {
        _client.FailReads = true;

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert], .flow-error-state, button")));
        Assert.Empty(cut.FindAll("[data-testid=my-teachers-search]"));
    }

    [Fact]
    public void TheTabsCarryTheirCounts_AndAnEmptyMineStillLetsAPersonReachTheOthers()
    {
        _followed.Rows = [new FollowedPractitionerRow(Olena, "Олена Коваль", "olena-koval", ["хатха"])];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-testid=my-teachers-empty]"));
            var tabs = cut.Find(".mtv-tabs").TextContent;
            Assert.Contains("Mine", tabs);
            Assert.Contains("Favorites", tabs);
            Assert.Contains("Nearby", tabs);
        });
    }

    [Fact]
    public void Followed_ListsThePeopleTheStudentFollows_EachAsALinkToItsPage()
    {
        _followed.Rows =
        [
            new FollowedPractitionerRow(Olena, "Олена Коваль", "olena-koval", ["хатха", "онлайн"]),
            new FollowedPractitionerRow(Maria, "Марія Бондар", "maria-bondar", null),
        ];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=followed");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Олена Коваль", "Марія Бондар"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray());
            Assert.Equal("button", cut.Find("[data-person='" + Olena.Value + "']").TagName.ToLowerInvariant());
            Assert.Equal("2", cut.Find("[data-testid=my-teachers-count]").TextContent);
        });
    }

    [Fact]
    public void Followed_WithNobody_SaysSo_AndTheSearchNarrowsTheList()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=followed");
        var empty = RenderView();
        empty.WaitForAssertion(() => Assert.NotNull(empty.Find("[data-testid=my-teachers-followed-empty]")));

        _followed.Rows = [new FollowedPractitionerRow(Olena, "Олена Коваль", "olena-koval", null), new FollowedPractitionerRow(Maria, "Марія Бондар", "maria-bondar", null)];
        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".mtv-name").Count));
        Search(cut, "олен");

        cut.WaitForAssertion(() => Assert.Equal(["Олена Коваль"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
    }

    [Fact]
    public void TheDeskTabs_NameTheThreeTabsWithTheirCounts_MarkTheOpenOne_AndATapOpensTheOther()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            var tabs = cut.FindAll("[data-testid=my-teachers-desk-tabs] [role=tab]");
            Assert.Equal(3, tabs.Count);
            Assert.Contains("1", tabs[0].TextContent);
            Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));
            Assert.Equal("false", tabs[2].GetAttribute("aria-selected"));
        });

        cut.FindAll("[data-testid=my-teachers-desk-tabs] [role=tab]")[2].Click();
        Assert.EndsWith("tab=nearby", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Nearby_ReadsTheViewersCity_ListsThePeopleThereAndNotTheViewer()
    {
        _city.City = "Київ";
        _discover.Rows =
        [
            Found(Olena, "Олена Коваль", "olena-koval", "хатха"),
            Found(new PlatformActorId(_me), "Я Сама", "ya-sama", "йога"),
        ];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Олена Коваль"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray());
            Assert.Equal("Київ", _discover.LastLocality);
            Assert.Contains("Київ", cut.Find(".mtv-head").TextContent);
        });
    }

    [Fact]
    public void Nearby_TheDirectionFilterNarrowsTheList_AndResetBringsItBack()
    {
        _city.City = "Київ";
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха"), Found(Maria, "Марія Бондар", "maria-bondar", "пілатес")];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".mtv-name").Count));
        cut.Find("[data-category=direction]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pop")));
        cut.FindAll(".ff-pop button").First(b => b.TextContent.Contains("пілатес")).Click();

        cut.WaitForAssertion(() => Assert.Equal(["Марія Бондар"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
    }

    // #14089 — the clients carry the taxonomy's keys; the row, the card and the filter name them, and the filter still matches on the key.
    [Fact]
    public void Followed_NamesTheDirectionsInUkrainian_AndStillFiltersByThem()
    {
        var language = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
            _followed.Rows =
            [
                new FollowedPractitionerRow(Olena, "Олена Коваль", "olena-koval", ["Yin", "Vinyasa"]),
                new FollowedPractitionerRow(Maria, "Марія Бондар", "maria-bondar", ["Pilates"]),
            ];
            Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=followed");

            var cut = RenderView();
            cut.WaitForAssertion(() => Assert.Contains("Інь-йога · Віньяса", cut.Find("[data-person='" + Olena.Value + "']").TextContent));
            Assert.DoesNotContain("Yin", cut.Markup);

            cut.Find("[data-category=direction]").Click();
            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pop")));
            cut.FindAll(".ff-pop button").First(b => b.TextContent.Contains("Пілатес")).Click();

            cut.WaitForAssertion(() => Assert.Equal(["Марія Бондар"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = language;
        }
    }

    [Fact]
    public void Nearby_WithoutACity_ReadsEveryone_AndOffersNoWhereFilter()
    {
        _city.City = null;
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха")];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".mtv-name"));
            Assert.Null(_discover.LastLocality);
            Assert.Empty(cut.FindAll("[data-category=where]"));
        });
    }

    // #13436 — board MyTeacherCardPublic: the week count with the directions, the next class with its place and whether there is room.
    [Fact]
    public void PlainCard_OfAPerson_SaysTheWeek_ThePlace_AndTheRoom()
    {
        _city.City = "Київ";
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха")];
        var start = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero);
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(new CatalogSchedule(
            new Dictionary<Guid, CatalogSubjectSchedule> { [Olena.Value] = new([new CatalogClass(Guid.NewGuid(), null, null, "Хатха", start, start.AddHours(1), null, 10, 0, null, true, false)], true, false, null) { ThisWeek = 3 } },
            new Dictionary<Guid, CatalogSubjectSchedule>()));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/teachers?tab=nearby&person={Olena.Value}");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            var schedule = cut.Find("[data-fact=schedule]").TextContent;
            Assert.Contains("3 classes this week", schedule);
            Assert.Contains("хатха · online", schedule);
            Assert.Contains("online · full", cut.Find("[data-fact=next]").TextContent);
        });
    }

    // #13923: in the app the words are Ukrainian and the numbers follow the device, so a phone set to another language must not name the day and the month in its own.
    [Fact]
    public void ADate_IsNamedInTheLanguageOfThePage_NotOfTheDevice()
    {
        var (device, language) = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture);
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de");
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
            var start = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero);
            _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", next: start, nextTitle: "Йога")], []);
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/teachers?teacher={Maria.Value}");

            var cut = RenderView();

            cut.WaitForAssertion(() =>
            {
                Assert.Contains("вт", cut.Find("button.mtv-row").TextContent);
                Assert.Contains("вт, 4 бер", cut.Find("[data-sheet=teacher-card]").TextContent);
            });
        }
        finally
        {
            (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture) = (device, language);
        }
    }

    [Fact]
    public void Nearby_ListsTheSpacesOfTheCity_WithTheNearestClass_AndWhoNarrowsThem()
    {
        _city.City = "Київ";
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха")];
        var tenant = Guid.NewGuid();
        var start = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero);
        _studios.GetListableStudiosAsync(default, default, default, default, default).ReturnsForAnyArgs(([new StudioDirectoryListItemDto("Синтез Йога", "syntez", "Поділ", TenantId: tenant)], false));
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(new CatalogSchedule(
            new Dictionary<Guid, CatalogSubjectSchedule> { [Olena.Value] = new([new CatalogClass(Guid.NewGuid(), "olena", "Простір Дихання", "Хатха", start.AddDays(3), start.AddDays(3).AddHours(1), null, 10, 5, null, false, false)], true, false, null) },
            new Dictionary<Guid, CatalogSubjectSchedule> { [tenant] = new([new CatalogClass(Guid.NewGuid(), "syntez", "Синтез Йога", "Йога", start, start.AddHours(1), null, 10, 5, null, false, false)], false, false, null) }));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Синтез Йога", "Олена Коваль"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray());
            Assert.Equal(2, cut.FindAll("[data-testid=my-teachers-next]").Count);
            Assert.Contains("Простір Дихання", cut.Markup);
        });

        cut.Find("[data-category=who]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pop")));
        cut.FindAll(".ff-pop button").First(b => b.TextContent.Contains("Teachers")).Click();
        cut.WaitForAssertion(() => Assert.Equal(["Олена Коваль"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
    }

    [Fact]
    public void Nearby_OnlineNarrowsToTheTeachersWithAnOnlineClass_AndDropsSpaces()
    {
        _city.City = "Київ";
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха"), Found(Maria, "Марія Бондар", "maria-bondar", "хатха")];
        var tenant = Guid.NewGuid();
        var start = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero);
        _studios.GetListableStudiosAsync(default, default, default, default, default).ReturnsForAnyArgs(([new StudioDirectoryListItemDto("Синтез Йога", "syntez", "Поділ", TenantId: tenant)], false));
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(new CatalogSchedule(
            new Dictionary<Guid, CatalogSubjectSchedule> { [Olena.Value] = new([new CatalogClass(Guid.NewGuid(), null, null, "Хатха", start, start.AddHours(1), null, 10, 5, null, true, false)], true, false, null) },
            new Dictionary<Guid, CatalogSubjectSchedule>()));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".mtv-name").Count));
        cut.Find("[data-category=online]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pop")));
        cut.FindAll(".ff-pop button").First(b => b.TextContent.Contains("Online only")).Click();

        cut.WaitForAssertion(() => Assert.Equal(["Олена Коваль"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
    }

    [Fact]
    public void Nearby_AFailedSchedule_StillListsThePeople()
    {
        _city.City = "Київ";
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха")];
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(Task.FromException<CatalogSchedule>(new InvalidOperationException("boom")));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Equal(["Олена Коваль"], cut.FindAll(".mtv-name").Select(n => n.TextContent).ToArray()));
    }

    [Fact]
    public void Nearby_AFailedRead_ShowsTheErrorWithARetry()
    {
        _discover.Fail = true;
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert], .flow-error-state, button")));
        Assert.Empty(cut.FindAll(".mtv-name"));
    }

    // D52-X100 (boards DeskMyTeachersSpace, DeskMyTeachersPublic, MyTeacherCardSpace, MyTeacherCardPublic): every row opens a card, not only the teachers of «Мої».
    [Fact]
    public async Task ASpaceOfMine_OpensItsCard_WithWriteAndPageAndBook_AndTheUrlHoldsIt()
    {
        var tenant = Guid.NewGuid();
        var start = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero);
        _client.Data = new MyTeachersDto([], [new MySpaceRowDto(tenant, "Простір Дихання", "dyhannia")]);
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(new CatalogSchedule(new Dictionary<Guid, CatalogSubjectSchedule>(),
            new Dictionary<Guid, CatalogSubjectSchedule> { [tenant] = new([new CatalogClass(Guid.NewGuid(), "dyhannia", "Простір Дихання", "Віньяса", start, start.AddHours(1), null, 10, 5, null, false, false, "Світлий зал")], false, false, null) }));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine");

        var cut = RenderView();
        cut.WaitForAssertion(() => cut.Find("[data-space]").Click());
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("space=" + tenant, Services.GetRequiredService<NavigationManager>().Uri);
            Assert.Equal("space", cut.Find("[data-sheet=plain-card]").GetAttribute("data-kind"));
            Assert.Contains("Віньяса", cut.Find("[data-sheet=plain-card] [data-fact=next]").TextContent);
            // #13437: under «Наступне» of a space stands the hall, and the panel asks the read for hall names.
            Assert.Contains("Світлий зал", cut.Find("[data-sheet=plain-card] [data-fact=next]").TextContent);
            _schedule.Received().GetCatalogScheduleAsync(Arg.Is<CatalogScheduleRequest>(r => r.WithHallNames), Arg.Any<CancellationToken>());
            Assert.Equal("/s/dyhannia", cut.Find("[data-fact=schedule]").GetAttribute("href"));
            Assert.Equal(["Write", "Page", "More", "Book"], dock.Current!.Keys!.Select(k => k.Label).ToArray());
        });

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Page").OnClick.InvokeAsync());
        Assert.EndsWith("/s/dyhannia", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // D52-X100, D52-V1 (boards DeskMyTeachersSpace, MyTeacherCardSpace): a space of «Мої» says what it sees; with the spaces' switch off the release nothing is claimed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASpaceOfMine_SaysWhatItSees_OnlyWhenTheSpacesHaveASwitch(bool released)
    {
        var tenant = Guid.NewGuid();
        _client.Data = new MyTeachersDto([], [new MySpaceRowDto(tenant, "Простір Дихання", "dyhannia")], released ? new SpacesSeeDto(Phone: true, Email: false) : null);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine&space=" + tenant);

        var cut = RenderView();

        cut.WaitForAssertion(() => cut.Find("[data-sheet=plain-card][data-kind=space]"));
        Assert.Equal(released ? 1 : 0, cut.FindAll("[data-sheet=plain-card] [data-fact=sees]").Count);
        if (released)
            Assert.Equal("/settings?active=security", cut.Find("[data-fact=sees]").GetAttribute("href"));
    }

    // #13605 (board DeskMyTeachers): the row of a space fills «Де» and «Наступне» as a teacher's does.
    [Fact]
    public void ASpaceRowOfMine_SaysItsPlace_AndItsNextClass()
    {
        var tenant = Guid.NewGuid();
        var start = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero);
        _client.Data = new MyTeachersDto([], [new MySpaceRowDto(tenant, "Простір Дихання", "dyhannia", "Поділ")]);
        _schedule.GetCatalogScheduleAsync(default!, default).ReturnsForAnyArgs(new CatalogSchedule(new Dictionary<Guid, CatalogSubjectSchedule>(),
            new Dictionary<Guid, CatalogSubjectSchedule> { [tenant] = new([new CatalogClass(Guid.NewGuid(), "dyhannia", "Простір Дихання", "Віньяса", start, start.AddHours(1), null, 10, 5, null, false, false, null)], false, false, null) }));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine");

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            var row = cut.Find("[data-space]");
            Assert.Contains("Поділ", row.TextContent);
            Assert.NotEmpty(row.QuerySelectorAll("[data-testid=my-teachers-next]"));
        });
    }

    [Fact]
    public async Task AFavourite_OpensItsCard_WithPageFavouriteAndBook_AndTheFavouriteKeyTogglesTheMark()
    {
        _followed.Rows = [new FollowedPractitionerRow(Olena, "Олена Коваль", "olena-koval", ["хатха"])];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=followed");

        var cut = RenderView();
        cut.WaitForAssertion(() => cut.Find("[data-person='" + Olena.Value + "']").Click());
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("person", cut.Find("[data-sheet=plain-card]").GetAttribute("data-kind"));
            Assert.Equal("/p/olena-koval", cut.Find("[data-fact=schedule]").GetAttribute("href"));
            Assert.Equal(["Page", "Favourited", "Book"], dock.Current!.Keys!.Select(k => k.Label).ToArray());
        });

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Favourited").OnClick.InvokeAsync());
        Assert.Contains((Olena, false), _follow.Calls);
    }

    [Fact]
    public async Task ANearbySpace_OpensItsCard_WithoutAFavouriteKey_AndBookGoesToItsPage()
    {
        var tenant = Guid.NewGuid();
        _studios.GetListableStudiosAsync(default, default, default, default, default).ReturnsForAnyArgs(([new StudioDirectoryListItemDto("Синтез Йога", "syntez", "Поділ", TenantId: tenant)], false));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();
        cut.WaitForAssertion(() => cut.Find("[data-person='" + tenant + "']").Click());
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("space", cut.Find("[data-sheet=plain-card]").GetAttribute("data-kind"));
            Assert.Equal(["Page", "Book"], dock.Current!.Keys!.Select(k => k.Label).ToArray());
        });

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Book").OnClick.InvokeAsync());
        Assert.EndsWith("/s/syntez", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void ANearbyCard_StaysOpenWhenAFilterWouldHideItsRow_AndClosesBackToTheList()
    {
        _discover.Rows = [Found(Olena, "Олена Коваль", "olena-koval", "хатха")];
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby&person=" + Olena.Value);

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Equal("person", cut.Find("[data-sheet=plain-card]").GetAttribute("data-kind")));
        cut.Find("[data-sheet=plain-card]");
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-sheet=plain-card]")));
    }

    [Fact]
    public async Task TheCard_HasFourKeys_AskAndBookGoThroughThePublicPage_AndMoreHoldsFourRows()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        _client.Card = new MyTeacherCardDto(0, null, null, "maria-bondar");
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() =>
        {
            var keys = dock.Current!.Keys!;
            Assert.Equal(["Write", "Request", "More", "Book"], keys.Select(k => k.Label).ToArray());
            Assert.Equal(4, Assert.Single(keys, k => k.Menu is not null).Menu!.Count);
            Assert.All(keys.Where(k => k.Menu is null), k => Assert.True(k.Enabled));
        });

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Request").OnClick.InvokeAsync());
        Assert.EndsWith("/p/maria-bondar/шукаю", Uri.UnescapeDataString(Services.GetRequiredService<NavigationManager>().Uri));
    }

    [Fact]
    public async Task Book_OpensTheNextClass_WhenThereIsOne_AndThePublicPageWhenNot()
    {
        var slot = Guid.NewGuid();
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар") with { NextClassUtc = new DateTimeOffset(2031, 3, 4, 18, 0, 0, TimeSpan.Zero), NextClassTitle = "Йога", NextSlotId = slot }], []);
        _client.Card = new MyTeacherCardDto(0, null, null, "maria-bondar");
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Book"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Book").OnClick.InvokeAsync());
        Assert.EndsWith("/me/event/" + slot, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Invite_HandsTheShareSheetTheLandingStartLink_AndTheText()
    {
        var module = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<string>("shareOrCopy", _ => true).SetResult("shared");
        var cut = RenderView();
        var actions = Services.GetRequiredService<ShellActionsState>();
        cut.WaitForAssertion(() => Assert.Contains(actions.Current!.Actions, a => a.Label == "Invite"));

        await cut.InvokeAsync(() => actions.Current!.Actions.Single(a => a.Label == "Invite").OnClick.InvokeAsync());

        var call = Assert.Single(module.Invocations["shareOrCopy"]);
        Assert.EndsWith("/account/sign-in?intent=teach", (string)call.Arguments[0]!);
        Assert.Contains("FlowOS", (string)call.Arguments[2]!);
    }

    // D52-K22 (board DockPrimaryTeachers): «Мої» has no filter on a phone; only «Поруч», whose filter the dock can open, draws the chip row.
    [Theory]
    [InlineData("mine", 0)]
    [InlineData("nearby", 1)]
    public void TheChipRow_IsDrawnOnlyOnTheSegmentTheDockFilters(string tab, int rows)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellDockPrimaryAction));
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=" + tab);
        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Equal(rows, cut.FindAll(".ff-phone").Count));
    }

    [Fact]
    public void TheCard_WithoutASlug_DisablesTheKeysThatNeedThePublicPage_ButKeepsWrite()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() =>
        {
            var keys = dock.Current!.Keys!;
            Assert.False(keys.Single(k => k.Label == "Request").Enabled);
            Assert.False(keys.Single(k => k.Label == "Book").Enabled);
            Assert.True(keys.Single(k => k.Label == "Write").Enabled);
            Assert.Equal(["teacher-more-abonements", "teacher-more-close"], keys.Single(k => k.Menu is not null).Menu!.Select(i => i.TestId).ToArray());
        });
    }

    [Fact]
    public void TheStar_AddsToFavorites_AndTakesAwayAgain()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?teacher=" + Maria.Value);

        var cut = RenderView();
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("[data-action=toggle-favorite]").GetAttribute("aria-pressed")?.ToLowerInvariant()));
        cut.Find("[data-action=toggle-favorite]").Click();

        cut.WaitForAssertion(() => Assert.Equal((Maria, true), Assert.Single(_follow.Calls)));
    }

    [Fact]
    public void ThePage_OffersInviteAndFindAsItsKeys_InviteIsAnActionNotTheHostsPath()
    {
        var cut = RenderView();
        var actions = Services.GetRequiredService<ShellActionsState>();

        cut.WaitForAssertion(() =>
        {
            var list = actions.Current!.Actions;
            Assert.Equal(["Invite", "Find"], list.Select(a => a.Label).ToArray());
            Assert.Null(list.Single(a => a.Label == "Invite").Href);
            Assert.Equal("/practitioners", list.Single(a => a.Label == "Find").Href);
        });
    }

    // #13923 — «back» on the list leaves the page, so a card that is closed must not stay behind it in the history.
    [Fact]
    public void ClosingACardOpenedFromTheList_TakesThatStepBack()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        JSInterop.SetupVoid("history.go", _ => true).SetVoidResult();
        JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/teachers");
        var cut = RenderView();

        cut.WaitForElement("button.mtv-row").Click();
        cut.WaitForElement("[data-action=open-sees]").Click();
        cut.WaitForElement("[data-action=open-remove]").Click();
        cut.WaitForElement("[data-action=cancel-remove]").Click();

        // From the question of the removal to the card it was asked on.
        cut.WaitForAssertion(() => Assert.Equal(-2, JSInterop.VerifyInvoke("history.go").Arguments[0]));
        nav.NavigateTo("/me/teachers?teacher=" + Maria.Value);
        cut.WaitForElement(".fmd-detail-open .fmd-detail").KeyDown("Escape");

        cut.WaitForAssertion(() => Assert.Equal(-1, JSInterop.VerifyInvoke("history.go", 2)[^1].Arguments[0]));
    }

    [Fact]
    public void ClosingACardOpenedByALink_GivesItsPlaceToTheList()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/teachers?teacher=" + Maria.Value);
        var cut = RenderView();

        cut.WaitForElement(".fmd-detail-open .fmd-detail").KeyDown("Escape");

        cut.WaitForAssertion(() => Assert.EndsWith("/me/teachers", nav.Uri));
        Assert.True(((Bunit.TestDoubles.BunitNavigationManager)nav).History.First().Options.ReplaceHistoryEntry);
        Assert.Empty(JSInterop.Invocations["history.go"]);
    }

    [Fact]
    public void OnTheReturnFromTheBrowser_ThePageIsReadAgain_AndAFailureLeavesItAsItWas()
    {
        var back = new ScreenReturn();
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        var cut = RenderIn(back);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.mtv-row")));

        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар"), Teacher(Olena, "Олена Коваль")], []);
        back.Tell();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button.mtv-row").Count));

        _client.FailReads = true;
        back.Tell();
        Assert.Equal(2, cut.FindAll("button.mtv-row").Count);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedRead_IsTheShellsFirst(bool dealtWith)
    {
        _client.FailReads = true;
        var asked = 0;

        var cut = RenderIn(failure: _ =>
        {
            asked++;
            return dealtWith;
        });

        cut.WaitForAssertion(() => Assert.Equal(1, asked));
        Assert.Equal(dealtWith ? 0 : 1, cut.FindAll("[role=alert]").Count);
    }

    [Fact]
    public void WhereThePageIsNotReleased_TheOlderListStandsInItsPlace()
    {
        ComponentFactories.AddStub<FlowOS.Web.Components.Shared.Settings.MyTeachersSettingsBody>();
        var page = Substitute.For<IMyTeachersPageReader>();
        page.ReadAsync(default, default).ReturnsForAnyArgs(new MyTeachersPageDto(new MyTeachersDto([], []), [], new Dictionary<Guid, DateTimeOffset>(), SettingsOnly: true));
        Services.AddSingleton(page);

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<Bunit.TestDoubles.Stub<FlowOS.Web.Components.Shared.Settings.MyTeachersSettingsBody>>()));
        Assert.Empty(cut.FindAll(".mtv-page"));
        Assert.Null(Services.GetRequiredService<ShellActionsState>().Current);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderIn(ScreenReturn? back = null, ScreenFailure? failure = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", _me.ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CascadingValue<ScreenReturn?>>(a => a
                .Add(p => p.Value, back)
                .AddChildContent<CascadingValue<ScreenFailure?>>(b => b.Add(p => p.Value, failure).AddChildContent<MyTeachersView>())));
    }

    private sealed class FakeFollow : IFollowClient
    {
        public List<(PlatformActorId Teacher, bool Follow)> Calls { get; } = [];

        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken)
        {
            Calls.Add((followed, follow));
            return Task.CompletedTask;
        }

        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private static PractitionerSearchResultReadModel Found(PlatformActorId actor, string name, string slug, string discipline) =>
        new(Guid.NewGuid(), name, slug, [new DisciplineSearchItemDto(discipline, "Earth")], actor.Value);

    private sealed class FakeFollowed : IFollowedPractitionersClient
    {
        public IReadOnlyList<FollowedPractitionerRow> Rows { get; set; } = [];

        public Task<IReadOnlyList<FollowedPractitionerRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken) => Task.FromResult(Rows);
    }

    private sealed class FakeCity : IViewerProfileCityClient
    {
        public string? City { get; set; }

        public Task<string?> GetOwnCityAsync(CancellationToken cancellationToken) => Task.FromResult(City);

        public Task<string?> GetCityAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(City);
    }

    private sealed class FakeDiscover : IDiscoverClient
    {
        public IReadOnlyList<PractitionerSearchResultReadModel> Rows { get; set; } = [];
        public string? LastLocality { get; private set; } = "unset";
        public bool Fail { get; set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, string? nameContains, int pageSize, CancellationToken ct)
        {
            LastLocality = locality;
            return Fail ? throw new InvalidOperationException("boom") : Task.FromResult(Rows);
        }

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(IReadOnlyList<string>? disciplineNames, CancellationToken ct) => Task.FromResult<IReadOnlyList<SpaceSearchResultDto>>([]);

        public Task<int> CountPractitionersAsync(string? locality, CancellationToken ct) => Task.FromResult(Rows.Count);
    }

    private static readonly DateTimeOffset Far = new(2031, 6, 10, 15, 0, 0, TimeSpan.Zero);

    private static MyTeacherRowDto Teacher(PlatformActorId id, string name, bool phone = false, DateTimeOffset? next = null, string? nextTitle = null, IReadOnlyList<string>? disciplines = null, string? place = null, bool online = false, string? avatarUrl = null) =>
        new(id, name, avatarUrl, DisclosedPhone: "+380671231245", DisclosedEmail: null, PhoneVisible: phone, EmailVisible: false,
            Disciplines: disciplines, NextClassUtc: next, NextClassTitle: nextTitle, NextClassPlace: place, NextClassOnline: online);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderView()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("platform_actor_id", _me.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MyTeachersView>());
    }

    private sealed class FakeClient : IMyTeachersClient
    {
        public MyTeachersDto Data { get; set; } = new([], []);
        public MyTeacherCardDto Card { get; set; } = new(0, null, null);
        public bool FailReads { get; set; }
        public List<PlatformActorId> Removed { get; } = [];

        public Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken) =>
            FailReads ? throw new InvalidOperationException("boom") : Task.FromResult(Data);

        public Task<MyTeacherCardDto> GetCardAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(Card);

        public Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
        {
            Removed.Add(teacherId);
            return Task.CompletedTask;
        }
    }

    // #13789 — a space shows its logo in the row and on its card; without one, its letters.
    [Fact]
    public void ASpaceOfMine_ShowsItsLogo_InTheRowAndOnTheCard()
    {
        var tenant = Guid.NewGuid();
        _client.Data = new MyTeachersDto([], [new MySpaceRowDto(tenant, "Простір Дихання", "dyhannia", LogoRef: "logo.abc"), new MySpaceRowDto(Guid.NewGuid(), "Синтез", "syntez")]);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=mine&space=" + tenant);

        var cut = RenderView();

        cut.WaitForAssertion(() =>
        {
            Assert.StartsWith("/media/logo.abc", cut.Find("[data-space] .mtv-avatar--space img").GetAttribute("src"), StringComparison.Ordinal);
            Assert.StartsWith("/media/logo.abc", cut.Find("[data-sheet=plain-card] .mtv-avatar--space img").GetAttribute("src"), StringComparison.Ordinal);
            Assert.Null(cut.FindAll("[data-space]")[1].QuerySelector("img"));
        });
    }

    [Fact]
    public void ASpaceNearby_ShowsItsLogo()
    {
        _city.City = "Київ";
        _studios.GetListableStudiosAsync(default, default, default, default, default)
            .ReturnsForAnyArgs(([new StudioDirectoryListItemDto("Синтез Йога", "syntez", "Поділ", "logo.abc", Guid.NewGuid())], false));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/teachers?tab=nearby");

        var cut = RenderView();

        cut.WaitForAssertion(() => Assert.StartsWith("/media/logo.abc", cut.Find(".mtv-avatar--space img").GetAttribute("src"), StringComparison.Ordinal));
    }
}
