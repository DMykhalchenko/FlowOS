// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using CataloguePage = FlowOS.Web.Components.Pages.Public.ClassCataloguePage;

namespace FlowOS.Tests.Component;

// #13234, D52-C16/C16b — the week and the month of a group page, the dates and times of day of «Коли», and the sixty days only they read.
public sealed class ClassCatalogueCalendarTests : FlowOSTestContext
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }""");

    // Tuesday 10 November 2026, 10:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 10);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private IClassCatalogueClient _client = null!;

    public ClassCatalogueCalendarTests() => CultureInfo.CurrentUICulture = new CultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    // A class <paramref name="days"/> from today at <paramref name="hour"/> by the Kyiv clock (UTC+2 in November).
    private static ClassCatalogueRow Row(string title, int days, int hour, int? free = 8) =>
        new(Guid.NewGuid(), At(days, hour), At(days, hour).AddHours(1), title, "yoga", "Марія", "prostir", "Простір",
            null, 30_000, false, "Vinyasa", FreeSeats: free);

    private static DateTimeOffset At(int days, int hour) => new DateTimeOffset(Now.UtcDateTime.Date, TimeSpan.Zero).AddDays(days).AddHours(hour - 2);

    private static readonly ClassCatalogueRow Tonight = Row("Сьогодні ввечері", 0, 19);
    private static readonly ClassCatalogueRow Tomorrow = Row("Завтра зранку", 1, 9);
    private static readonly ClassCatalogueRow Saturday = Row("Субота вдень", 4, 13);
    private static readonly ClassCatalogueRow Far = Row("Через сорок днів", 40, 9);

    private IRenderedComponent<CataloguePage> Render(string query, string city = "kyiv", string? group = "yoga", ClassCatalogueRow[]? calendar = null)
    {
        var target = new ClassCatalogueTarget(city, group);
        ClassCatalogueRow[] near = [Tonight, Tomorrow, Saturday];
        _client = Substitute.For<IClassCatalogueClient>();
        _client.GetPageAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>()).Returns(new ClassCataloguePageContent(target, near, 1, 1, 30_000));
        _client.GetCalendarAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>()).Returns(new ClassCataloguePageContent(target, calendar ?? [.. near, Far], 1, 1, 30_000));
        _client.GetPlacedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]));
        var resolved = new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 12, 4);
        var resolver = Substitute.For<IClassCatalogueResolver>();
        resolver.ResolveAsync(target, Arg.Any<CancellationToken>()).Returns(resolved);
        resolver.ResolveAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([resolved]));
        Services.AddSingleton<ICityReference>(Cities);
        Services.AddSingleton(_client);
        Services.AddSingleton(resolver);
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now)));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/classes/{city}{(group is null ? null : "/" + group)}{query}");

        return Render<CataloguePage>(p => p.Add(c => c.City, city).Add(c => c.Group, group));
    }

    private IRenderedComponent<CataloguePage> RenderCity(string query, string? city = "kyiv")
    {
        var target = new ClassCatalogueTarget(city, null);
        var yoga = new ClassCatalogueResolution(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4);
        var online = new ClassCatalogueResolution(new ClassCatalogueTarget("online", "yoga"), ClassCataloguePageState.Indexable, 5, 2);
        var town = new ClassCatalogueResolution(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 12, 4);
        var resolved = city is null ? new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 17, 6) : town;
        ClassCatalogueRow[] near = [Tonight, Tomorrow, Saturday];
        _client = Substitute.For<IClassCatalogueClient>();
        _client.GetPageAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>()).Returns(new ClassCataloguePageContent(target, near, 1, 1, 30_000));
        _client.GetCalendarAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>()).Returns(new ClassCataloguePageContent(target, [.. near, Far], 1, 1, 30_000));
        _client.GetPlacedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]));
        var resolver = Substitute.For<IClassCatalogueResolver>();
        resolver.ResolveAsync(target, Arg.Any<CancellationToken>()).Returns(resolved);
        resolver.ResolveAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([town, yoga, online]));
        Services.AddSingleton<ICityReference>(Cities);
        Services.AddSingleton(_client);
        Services.AddSingleton(resolver);
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now)));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/classes{(city is null ? null : "/" + city)}{query}");

        return Render<CataloguePage>(p => p.Add(c => c.City, city));
    }

    // D52-C16d — the calendar of a whole city, entered from the «Заняття» tab and the city page.
    [Fact]
    public void TheCityPage_LinksToItsCalendar()
    {
        var cut = RenderCity(string.Empty);

        Assert.EndsWith("/classes/kyiv?view=week", cut.Find("a.cc-chip--view").GetAttribute("href"), StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll(".cc-cards"));
        Assert.Empty(cut.FindAll(".cc-cal"));
    }

    // Boards ClassCatalogueWeek «9–15 лист», ClassCatalogueMonth «Листопад» and their Desk pairs «9–15 листопада», «Листопад 2026».
    [Theory]
    [InlineData("?view=week", "9–15 лист", "9–15 листопада")]
    [InlineData("?view=month", "Листопад", "Листопад 2026")]
    public void ThePhone_WritesAShortHeading_AndTheDesktopTheWholeOne(string query, string phone, string desktop)
    {
        var cut = RenderCity(query);

        Assert.Equal(phone, cut.Find(".cc-cal-title .cc-cal-short").TextContent);
        Assert.Equal(desktop, cut.Find(".cc-cal-title .cc-cal-long").TextContent);
    }

    [Fact]
    public void TheCitysCalendar_ShowsTheCity_AndADirectionChipLeadsToItsCalendar()
    {
        var cut = RenderCity("?view=month&free=1");

        Assert.NotEmpty(cut.FindAll(".cc-cal"));
        Assert.Empty(cut.FindAll(".cc-cards"));
        Assert.EndsWith("/classes/kyiv?free=1", cut.Find("a.cc-chip--view").GetAttribute("href"), StringComparison.Ordinal);
        var chips = cut.FindAll(".cc-filters a").Select(a => a.GetAttribute("href")!).ToList();
        Assert.Contains(chips, h => h.EndsWith("/classes/kyiv/yoga?view=month&free=1", StringComparison.Ordinal));
        Assert.DoesNotContain(chips, h => h.Contains("/classes/online", StringComparison.Ordinal));
    }

    // Online has no page of its own (ClassCatalogueTarget), so there is no calendar for its card to open.
    [Fact]
    public void TheTab_PutsTheCalendarKeyOnEachCityCard_AndNotOnTheOnlineOne()
    {
        var cut = RenderCity(string.Empty, city: null);

        var key = Assert.Single(cut.FindAll("a.cc-chip--calendar"));
        Assert.EndsWith("/classes/kyiv?view=week", key.GetAttribute("href"), StringComparison.Ordinal);
    }

    private static string[] Titles(IRenderedComponent<CataloguePage> cut, string selector) => [.. cut.FindAll(selector).Select(e => e.TextContent.Trim())];

    [Theory]
    [InlineData("2026-11-12", "2026-11-11", null, "2026-11-11", "2026-11-12", ClassCatalogueTimes.None)]
    [InlineData("2026-11-12", null, "evening,morning", "2026-11-12", "2026-11-12", ClassCatalogueTimes.Morning | ClassCatalogueTimes.Evening)]
    [InlineData("12.11.2026", "soon", "night", null, null, ClassCatalogueTimes.None)]
    public void TheDatesAndTimesOfTheAddress_AreReadForgivingly(string? from, string? to, string? time, string? first, string? last, ClassCatalogueTimes times)
    {
        var filter = ClassCatalogueFilter.From(null, null, null, null, null, from, to, time);

        Assert.Equal((first, last, times), (filter.RangeFrom is { } f ? ClassCatalogueFilter.DateKey(f) : null, filter.RangeTo is { } l ? ClassCatalogueFilter.DateKey(l) : null, filter.Times));
    }

    [Theory]
    [InlineData(11, ClassCatalogueTimes.Morning)]
    [InlineData(12, ClassCatalogueTimes.Day)]
    [InlineData(16, ClassCatalogueTimes.Day)]
    [InlineData(17, ClassCatalogueTimes.Evening)]
    public void TimesOfDay_TurnAtNoonAndAtFive(int hour, ClassCatalogueTimes time) => Assert.Equal(time, ClassCatalogueFilter.TimeOf(hour));

    [Fact]
    public void ThePresets_AreCountedFromToday_AndAWeekStartsOnMonday()
    {
        var presets = ClassCatalogueDates.Presets(Today).ToDictionary(p => p.Key, p => (p.From, p.To));

        Assert.Equal((new DateOnly(2026, 11, 14), new DateOnly(2026, 11, 15)), presets["Weekend"]);
        Assert.Equal((Today, new DateOnly(2026, 11, 15)), presets["ThisWeek"]);
        Assert.Equal((new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 22)), presets["NextWeek"]);
        var sunday = ClassCatalogueDates.Presets(new DateOnly(2026, 11, 15)).Single(p => p.Key == "Weekend");
        Assert.Equal((new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 15)), (sunday.From, sunday.To));
    }

    [Fact]
    public void TheList_LinksToTheCalendar_AndReadsOnlyTheFortnight()
    {
        var cut = Render(string.Empty);

        Assert.EndsWith("/classes/kyiv/yoga?view=week", cut.Find("a.cc-chip--view").GetAttribute("href"), StringComparison.Ordinal);
        Assert.Equal(3, cut.FindAll(".cc-row").Count);
        _ = _client.DidNotReceive().GetCalendarAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ATimeOfDayAlone_KeepsTheListAtTheFortnight()
    {
        var cut = Render("?time=morning");

        Assert.Equal(["Завтра зранку"], Titles(cut, ".cc-row .cc-class"));
        _ = _client.DidNotReceive().GetCalendarAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ADayOfTheListsChips_DoesNotNarrowTheCalendarUnseen()
    {
        var cut = Render("?view=week&day=today");

        Assert.Equal(["Сьогодні ввечері", "Завтра зранку", "Субота вдень"], Titles(cut, ".cc-week-list .cc-class"));
    }

    [Fact]
    public void ADateBeyondTheFortnight_ListsTheClassOfTheSixtyDays()
    {
        var cut = Render("?from=2026-12-20&to=2026-12-20");

        Assert.Equal(["Через сорок днів"], Titles(cut, ".cc-row .cc-class"));
        Assert.Contains("20 груд", cut.Find(".cc-chip--applied").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWeek_ListsFromTheChosenDay_AndColumnsHoldEachDay()
    {
        var cut = Render("?view=week");

        Assert.Equal(7, cut.FindAll(".cc-strip-day").Count);
        Assert.Equal(7, cut.FindAll(".cc-column").Count);
        Assert.Equal(["Сьогодні ввечері", "Завтра зранку", "Субота вдень"], Titles(cut, ".cc-week-list .cc-class"));
        Assert.Empty(cut.FindAll(".cc-chip--day"));

        cut.FindAll(".cc-strip-day")[2].Click();

        Assert.Equal(["Завтра зранку", "Субота вдень"], Titles(cut, ".cc-week-list .cc-class"));
    }

    [Fact]
    public void TheWeekWithNoClassLeft_AndNoFilter_LeadsToTheNearestDayWithOne_AndOffersNoReset()
    {
        var cut = Render("?view=week", calendar: [Far]);

        Assert.Empty(cut.FindAll(".cc-cal-reset"));
        Assert.Empty(cut.FindAll(".cc-cal-nothing"));
        Assert.Equal(["Через сорок днів"], Titles(cut, ".cc-week-list .cc-class"));
    }

    [Fact]
    public void TheMonth_ShowsTheChosenDay_AndStepsToTheNext()
    {
        var cut = Render("?view=month");

        Assert.Equal(["Сьогодні ввечері"], Titles(cut, ".cc-panel .cc-class"));

        cut.Find(".cc-panel-next").Click();

        Assert.Equal(["Завтра зранку"], Titles(cut, ".cc-panel .cc-class"));
    }

    [Fact]
    public void WhenTheDatesAndTimeLeaveNothing_TheNearestClassesAreOffered()
    {
        var cut = Render("?view=month&from=2026-11-12&to=2026-11-13&time=morning");

        Assert.Equal("У ці дні зранку занять немає.", cut.Find(".cc-cal-nothing p").TextContent.Trim());
        Assert.Equal(7, cut.FindAll(".cc-cell").Count);
        Assert.Equal(["Завтра зранку", "Сьогодні ввечері", "Субота вдень"], Titles(cut, ".cc-near-title"));
        Assert.EndsWith("?view=month", cut.Find(".cc-cal-reset").GetAttribute("href"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWhenSheet_CountsEveryChoice_AndOpensThePageOfIt()
    {
        var cut = Render("?view=week");

        cut.Find("button.cc-chip--when").Click();
        Assert.Equal("Показати 4 заняття", cut.Find(".cc-when-show").TextContent.Trim());

        cut.FindAll(".cc-when-key").Single(k => k.TextContent.Trim() == "Сьогодні").Click();
        Assert.Equal("Показати 1 заняття", cut.Find(".cc-when-show").TextContent.Trim());

        cut.FindAll(".cc-when-key").Single(k => k.TextContent.Contains("Ранок", StringComparison.Ordinal)).Click();
        Assert.Equal("Показати 0 занять", cut.Find(".cc-when-show").TextContent.Trim());

        cut.Find(".cc-when-show").Click();

        Assert.EndsWith("/classes/kyiv/yoga?view=week&from=2026-11-10&to=2026-11-10&time=morning", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void APageWithoutACalendar_ReadsNoneOfItsAddress()
    {
        var cut = Render("?view=month&from=2026-12-20", city: "online");

        Assert.Empty(cut.FindAll(".cc-cal"));
        Assert.Empty(cut.FindAll(".cc-chip--view"));
        _ = _client.DidNotReceive().GetCalendarAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AClassPastTheFortnight_StaysOutOfThePages_AndInTheCalendar()
    {
        static ClassCataloguePlaced Placed(int days) => new("kyiv", "yoga",
            new PublicSlotDto(Guid.NewGuid(), Guid.NewGuid(), "Class", Now.AddDays(days), Now.AddDays(days).AddHours(1), 10, null, null, "Vinyasa", null, 30_000, null, "Class", "InPerson"), null);
        var placement = new ClassCataloguePlacement(null!, [Placed(1), Placed(20)]);

        var windowed = placement.Windowed(null!, Now.AddDays(ClassCatalogueThresholds.WindowDays));

        Assert.Single(windowed.Classes);
        Assert.Equal(2, windowed.Calendar.Count);
    }
}
