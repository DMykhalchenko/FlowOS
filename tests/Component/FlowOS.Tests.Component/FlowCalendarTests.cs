using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowCalendar — the consolidated calendar (supersedes FlowMonthGrid + FlowCalendarGrid).
// Covers Month grid (day headers, event-lines ≤5 + +N, day-panel of class rows → OnItemSelected
// (#2245), #1779 default-today), the Week feed-barrel (FlowFeedItem rows, item selection), and the
// header Тиждень/Місяць toggle.
public sealed class FlowCalendarTests : FlowOSTestContext
{
    // ── Month grid ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Month_ShowsSevenDayHeadersAndCellRange()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-day-hdr").Count == 7);

        Assert.Equal(7, cut.FindAll(".fcal-day-hdr").Count);
        var cells = cut.FindAll(".fcal-cell").Count;
        Assert.True(cells is >= 28 and <= 42, $"Expected 28–42 cells, got {cells}");
    }

    // #11449 (F2) — items of one start in a day's cell keep one order whatever order the loader returned them in: the id last.
    [Fact]
    public async Task Month_ItemsOfOneStart_AreListedByTheirId_InTheDaysCell()
    {
        var today = StudioToday;
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).Order().ToArray();
        var items = ids.Select((id, rank) => MakeItem($"T{rank}", today) with { Id = id }).Reverse().ToArray();

        var cut = RenderMonth(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count > 0);
        var texts = cut.FindAll(".fcal-cell--today .fcal-ev").Select(e => e.TextContent).ToList();
        Assert.Equal(["T0", "T1", "T2"], texts.Select(t => new[] { "T0", "T1", "T2" }.First(k => t.Contains(k, StringComparison.Ordinal))));
    }

    // #11449 (F2) — the week's list of a day keeps one order for items of one start, whatever order the loader returned them in.
    [Fact]
    public async Task Week_ItemsOfOneStart_AreListedByTheirId_InTheDaysList()
    {
        var today = StudioToday;
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).Order().ToArray();
        var items = ids.Select((id, rank) => MakeItem($"T{rank}", today) with { Id = id }).Reverse().ToArray();

        var cut = RenderWeek(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item").Count >= 3);
        var texts = cut.FindAll(".fcal-week-item").Select(e => e.TextContent).ToList();
        Assert.Equal(["T0", "T1", "T2"], texts.Select(t => new[] { "T0", "T1", "T2" }.First(k => t.Contains(k, StringComparison.Ordinal))));
    }

    [Fact]
    public async Task Month_WhenEmpty_StillRendersGrid_WithNoNote()
    {
        var cut = RenderMonth([]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-day-hdr").Count == 7);

        Assert.Equal(7, cut.FindAll(".fcal-day-hdr").Count);
        Assert.True(cut.FindAll(".fcal-cell").Count >= 28);
        Assert.Empty(cut.FindAll(".fcal-empty-note"));
        Assert.Empty(cut.FindAll(".fcal-empty"));
    }

    // #6491 — the grid renders COMPLETE weeks, so it routinely shows leading/trailing cells that
    // belong to the adjacent month (styled "other"). Before the fix, LoadItems was windowed to
    // exactly the calendar month ([StartOfMonth, nextMonth)), so an event on one of those adjacent
    // dates could never be fetched and the cell — though rendered — showed nothing, even though the
    // grid visibly draws that date. Pinned to September 2026, whose grid leads with Mon 31 Aug and
    // trails with Thu 1 – Sun 4 Oct (verified via the same Monday-first/complete-week rule the
    // component uses), so both adjacent-month fixtures are deterministic rather than date-of-run.
    //
    // The loader here — unlike RenderMonth's helper — actually HONOURS [from, to), the way a real
    // repository query does. RenderMonth's fixed-list loader ignores its window arguments entirely,
    // so it would return the fixture item regardless of what window the component requested and
    // this regression would have stayed green against the un-fixed component (caught the same way:
    // stashed the .razor fix, re-ran — RenderMonth's loader passed both tests unchanged).
    [Fact]
    public async Task Month_LeadingAdjacentMonthCell_ShowsItsEvent()
    {
        PinClock("2026-09-15T12:00:00Z");
        var leadingDate = new DateOnly(2026, 8, 31);

        var cut = RenderMonthWithWindowedLoader([MakeItem("Leading", leadingDate)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--other").Count > 0);

        var cell = cut.FindAll(".fcal-cell--other")
            .First(c => c.QuerySelector(".fcal-cell-num")!.TextContent == "31");
        Assert.NotEmpty(cell.QuerySelectorAll(".fcal-ev"));
    }

    [Fact]
    public async Task Month_TrailingAdjacentMonthCell_ShowsItsEvent()
    {
        PinClock("2026-09-15T12:00:00Z");
        var trailingDate = new DateOnly(2026, 10, 3);

        var cut = RenderMonthWithWindowedLoader([MakeItem("Trailing", trailingDate)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--other").Count > 0);

        var cell = cut.FindAll(".fcal-cell--other")
            .First(c => c.QuerySelector(".fcal-cell-num")!.TextContent == "3");
        Assert.NotEmpty(cell.QuerySelectorAll(".fcal-ev"));
    }

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderMonthWithWindowedLoader(TestCalItem[] items)
    {
        return ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (from, to) => Task.FromResult<IReadOnlyList<TestCalItem>>(
                items.Where(i => i.StartUtc >= from && i.StartUtc < to).ToList()))));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task Month_SwipePage_PagesTheMonthLikeTheArrows(int direction)
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        var initialPeriod = cut.Find(".fcal-period").TextContent;

        await cut.InvokeAsync(() => cut.Instance.SwipePage(direction));
        await cut.WaitForStateAsync(() => cut.Find(".fcal-period").TextContent != initialPeriod);

        var arrow = cut.FindAll(".fcal-nav-btn")[direction > 0 ? 1 : 0];
        var swiped = cut.Find(".fcal-period").TextContent;
        await arrow.ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.Find(".fcal-period").TextContent != swiped);
        Assert.NotEqual(initialPeriod, swiped);
    }

    // ── #8201 C1 — the header of DeskCalMonth / DeskCalWeek: the title, the round arrows, «Сьогодні» ──

    [Fact]
    public async Task Header_ABoardTitle_AMonthReadsMonthAndYear_AWeekReadsMonthAndTheDaysItSpans()
    {
        var month = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await month.WaitForStateAsync(() => month.FindAll(".fcal-cell").Count > 0);
        Assert.Equal(month.Find(".fcal-period").TextContent, month.Find(".fcal-title").TextContent);

        var week = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await week.WaitForStateAsync(() => week.FindAll(".fcal-week-day").Count > 0);
        Assert.Matches(@"^\p{L}+ · \d{1,2}–\d{1,2}$|^\p{L}+ \d{1,2} – \p{L}+ \d{1,2}$", week.Find(".fcal-title").TextContent.Trim());
    }

    [Theory]
    [InlineData(CalendarMode.Month)]
    [InlineData(CalendarMode.Week)]
    public async Task TodayPill_BringsTheWindowBack_FromAPagedWindow(CalendarMode mode)
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, mode)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-today").Count == 1);
        var home = cut.Find(".fcal-title").TextContent;

        await cut.Find(".fcal-nav-btn--next").ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.Find(".fcal-title").TextContent != home);
        var paged = cut.Find(".fcal-title").TextContent;

        await cut.Find(".fcal-today").ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.Find(".fcal-title").TextContent == home);
        Assert.NotEqual(paged, cut.Find(".fcal-title").TextContent);
        Assert.Equal(home, cut.Find(".fcal-title").TextContent);
    }

    // ── #8201 C2 — the FlowFilter row: «Пошук» and «Дисципліна» narrow the loaded window, «Скинути» undoes them ──

    private static TestCalItem Class(string title, DateOnly day, string discipline, string studio = "Studio") =>
        MakeItem(title, day, studioName: studio) with { DisciplineKeyValue = discipline };

    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderFilteredMonth()
    {
        var today = StudioToday;
        TestCalItem[] items =
        [
            Class("Hatha morning", today, "hatha"),
            Class("Vinyasa evening", today, "vinyasa"),
            Class("Pilates back", today, "pilates", studio: "Lotus"),
        ];
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items)));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);
        return cut;
    }

    // The classes of today's cell: the rows it draws (three at most) plus the «+N» its button counts — the cell holds the whole day, however it is cut.
    private static int LinesOnToday(IRenderedComponent<FlowCalendar<TestCalItem>> cut) =>
        cut.FindAll(".fcal-cell--today .fcal-ev").Count
        + (cut.FindAll(".fcal-cell--today .fcal-ev-more").FirstOrDefault() is { } more ? int.Parse(System.Text.RegularExpressions.Regex.Match(more.TextContent, "\\d+").Value) : 0);

    // D52-X83 (#12708) — with no status chosen, a past class that is not closed yet is still on the calendar of the person who leads it; a closed one is not.
    // The month is a past one (the 10th of last month), so every item is past whatever day the test runs.
    private async Task<IReadOnlyList<string>> DefaultStatusTitlesInAPastMonth(CalendarRole role, params TestCalItem[] items)
    {
        var lastMonth = StudioToday.AddMonths(-1);
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, role)
            .Add(c => c.StartDate, new DateOnly(lastMonth.Year, lastMonth.Month, 15))
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items)));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);
        return cut.FindAll(".fcal-ev").Select(e => e.TextContent).ToList();
    }

    private static TestCalItem APastClass(string title, int? closedCount)
    {
        var lastMonth = StudioToday.AddMonths(-1);
        return MakeItem(title, new DateOnly(lastMonth.Year, lastMonth.Month, 10)) with { ClosedCount = closedCount };
    }

    [Fact]
    public async Task DefaultStatus_ACreator_StillSeesAPastClassThatIsNotClosed_AndNotAClosedOne()
    {
        var titles = await DefaultStatusTitlesInAPastMonth(
            CalendarRole.Creator, APastClass("Still to close", null), APastClass("Already closed", 4));

        Assert.Contains(titles, t => t.Contains("Still to close"));
        Assert.DoesNotContain(titles, t => t.Contains("Already closed"));
    }

    [Fact]
    public async Task DefaultStatus_AConsumer_DoesNotSeeAPastClass()
    {
        var titles = await DefaultStatusTitlesInAPastMonth(CalendarRole.Consumer, APastClass("Past for a student", null));

        Assert.DoesNotContain(titles, t => t.Contains("Past for a student"));
    }

    [Fact]
    public async Task FilterRow_OffersSearchStatusAndDiscipline_NothingElse_BecauseNothingElseHasData()
    {
        var cut = await RenderFilteredMonth();

        Assert.Equal(["q", "status", "discipline"], cut.FindAll(".ff-row .ff-pill").Select(p => p.GetAttribute("data-category") ?? string.Empty).ToArray());
    }

    [Fact]
    public async Task FilterRow_NoDisciplinePill_WhenTheWindowCarriesOneDisciplineOnly()
    {
        var today = StudioToday;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([Class("A", today, "hatha"), Class("B", today, "hatha")])));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        Assert.Equal(["q", "status"], cut.FindAll(".ff-row .ff-pill").Select(p => p.GetAttribute("data-category") ?? string.Empty).ToArray());
    }

    [Fact]
    public async Task Search_NarrowsTheGrid_ByTitleStudioOrTeacher_AndResetBringsTheClassesBack()
    {
        var cut = await RenderFilteredMonth();
        var all = LinesOnToday(cut);
        Assert.True(all >= 3, $"the fixture puts three classes on today, the grid drew {all}");

        await cut.InvokeAsync(() => cut.Find(".ff-row .ff-pill[data-category='q']").Click());
        await cut.InvokeAsync(() => cut.Find("input[name='filter-search']").Change("lotus"));
        Assert.Equal(1, LinesOnToday(cut));

        await cut.InvokeAsync(() => cut.Find(".ff-reset").Click());
        Assert.Equal(all, LinesOnToday(cut));
    }

    [Fact]
    public async Task Discipline_NarrowsToTheChosenOnes_AndAnUnchosenClassStaysOut()
    {
        var cut = await RenderFilteredMonth();

        await cut.InvokeAsync(() => cut.Find(".ff-row .ff-pill[data-category='discipline']").Click());
        await cut.InvokeAsync(() => cut.FindAll(".ff-pop [role='checkbox']")[0].Click());
        var afterOne = LinesOnToday(cut);
        await cut.InvokeAsync(() => cut.FindAll(".ff-pop [role='checkbox']")[1].Click());
        var afterTwo = LinesOnToday(cut);

        Assert.Equal(1, afterOne);
        Assert.Equal(2, afterTwo);
    }

    // ── «Джерело» (boards RoleFilter, RoleFilterFollow, CalendarMonthFollow, DeskCalMonthFollow; D13-N5 as amended 03.11, #9446) ──────────────────────────────

    private static TestCalItem FollowedClass(string title, DateOnly day) =>
        Class(title, day, "hatha") with { RoleValue = CalendarEventRole.Following, SourceValue = CalendarEventSource.FollowedTeacher };

    private static TestCalItem FollowedSpaceClass(string title, DateOnly day) =>
        Class(title, day, "hatha") with { RoleValue = CalendarEventRole.Following, SourceValue = CalendarEventSource.FollowedStudio };

    private async Task<(IRenderedComponent<FlowCalendar<TestCalItem>> Cut, List<int> FollowedCalls)> RenderFollowable(params TestCalItem[] followed)
    {
        var today = StudioToday;
        TestCalItem[] own =
        [
            Class("Teach", today, "hatha") with { RoleValue = CalendarEventRole.Teaching },
            Class("Go", today, "hatha") with { RoleValue = CalendarEventRole.Attending },
        ];
        var calls = new List<int>();
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(own))
            .Add(c => c.LoadFollowed, (_, _) =>
            {
                calls.Add(1);
                return Task.FromResult<IReadOnlyList<TestCalItem>>(followed);
            }));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);
        return (cut, calls);
    }

    private const int SourceMine = 0;
    private const int SourceTeachers = 1;
    private const int SourceSpaces = 2;

    private static async Task OpenSourceAsync(IRenderedComponent<FlowCalendar<TestCalItem>> cut) =>
        await cut.InvokeAsync(() => cut.Find(".ff-row .ff-pill[data-category='source']").Click());

    private static async Task ToggleSourceAsync(IRenderedComponent<FlowCalendar<TestCalItem>> cut, int option) =>
        await cut.InvokeAsync(() => cut.FindAll(".ff-pop [role='checkbox']")[option].Click());

    [Fact]
    public async Task Source_IsOfferedWithAllThreeOn_AndTheFollowedClassesAreReadAndShownByDefault()
    {
        var (cut, calls) = await RenderFollowable(FollowedClass("Yin", StudioToday));

        await OpenSourceAsync(cut);
        var boxes = cut.FindAll(".ff-pop [role='checkbox']");

        Assert.Equal(["My events", "Favorite teachers", "Favorite spaces"], boxes.Select(o => o.TextContent.Trim()).ToList());
        Assert.All(boxes, o => Assert.Equal("true", o.GetAttribute("aria-checked")));
        Assert.Empty(cut.FindAll(".ff-pop .ff-pop-all"));
        Assert.Single(calls);
        cut.WaitForAssertion(() => Assert.Equal(3, LinesOnToday(cut)));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-roles-item").Count == 4);
        Assert.NotEmpty(cut.FindAll(".fcal-roles .fcal-ev-dot--following"));
    }

    [Fact]
    public async Task Source_NarrowsToTheOnesChosen_AllBringsThemBack_AndResetDoesToo()
    {
        var (cut, _) = await RenderFollowable(FollowedClass("Yin", StudioToday), FollowedSpaceClass("Hall", StudioToday));
        cut.WaitForAssertion(() => Assert.Equal(4, LinesOnToday(cut)));

        await OpenSourceAsync(cut);
        await ToggleSourceAsync(cut, SourceTeachers);
        cut.WaitForAssertion(() => Assert.Equal(3, LinesOnToday(cut)));
        Assert.DoesNotContain("Yin", cut.Markup);
        Assert.Equal("false", cut.FindAll(".ff-pop [role='checkbox']")[SourceTeachers].GetAttribute("aria-checked"));

        await cut.InvokeAsync(() => cut.Find(".ff-pop .ff-pop-all").Click());
        cut.WaitForAssertion(() => Assert.Equal(4, LinesOnToday(cut)));

        await ToggleSourceAsync(cut, SourceMine);
        await ToggleSourceAsync(cut, SourceSpaces);
        cut.WaitForAssertion(() => Assert.Equal(1, LinesOnToday(cut)));
        Assert.Contains("Yin", cut.Markup);

        await cut.InvokeAsync(() => cut.Find(".ff-reset").Click());
        cut.WaitForAssertion(() => Assert.Equal(4, LinesOnToday(cut)));
    }

    [Fact]
    public async Task MineAlone_StopsReadingTheFollowedClasses_AndShowsOnlyTheViewersOwn()
    {
        var (cut, calls) = await RenderFollowable(FollowedClass("Yin", StudioToday));
        Assert.Single(calls);

        await OpenSourceAsync(cut);
        await ToggleSourceAsync(cut, SourceTeachers);
        await ToggleSourceAsync(cut, SourceSpaces);

        cut.WaitForAssertion(() => Assert.Equal(2, LinesOnToday(cut)));
        Assert.Single(calls);
        Assert.Empty(cut.FindAll(".fcal-roles .fcal-ev-dot--following"));
    }

    [Fact]
    public async Task AFollowedClassThatIsAlsoTheViewersOwn_IsOneRow_ByTheirOwnRelation()
    {
        var today = StudioToday;
        var go = Class("Go", today, "hatha") with { RoleValue = CalendarEventRole.Attending };
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([go]))
            .Add(c => c.LoadFollowed, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(
                [go with { RoleValue = CalendarEventRole.Following, SourceValue = CalendarEventSource.FollowedTeacher }])));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        cut.WaitForAssertion(() => Assert.Equal(1, LinesOnToday(cut)));
    }

    // 22j — no mode: a teacher's or a host's calendar (Creator) shows the followed classes the filter asks for (all on at rest) — while every OTHER followed row stays off a creator's calendar (#7193).
    [Fact]
    public async Task ACreatorCalendar_ShowsTheFollowedClassesItAskedFor_AndStillDropsAnyOtherFollowedRow()
    {
        var today = StudioToday;
        TestCalItem[] own =
        [
            Class("Teach", today, "hatha") with { RoleValue = CalendarEventRole.Teaching },
            Class("Strange", today, "hatha") with { SourceValue = CalendarEventSource.FollowedStudio },
        ];
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(own))
            .Add(c => c.LoadFollowed, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([FollowedClass("Yin", today)])));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        cut.WaitForAssertion(() => Assert.Equal(2, LinesOnToday(cut)));
        Assert.Contains("Yin", cut.Markup);
        Assert.DoesNotContain("Strange", cut.Markup);
    }

    // Review finding: the host took the loader away (a changed scope) while a «Обрані» source was the only one chosen — the choice must not stay with nothing behind it, or the filter keeps nothing.
    [Fact]
    public async Task WhenTheFollowedLoaderGoesAway_TheChosenSourceIsDropped_AndTheOwnRowsComeBack()
    {
        var (cut, _) = await RenderFollowable(FollowedClass("Yin", StudioToday));
        await OpenSourceAsync(cut);
        await ToggleSourceAsync(cut, SourceMine);
        await ToggleSourceAsync(cut, SourceSpaces);
        cut.WaitForAssertion(() => Assert.Equal(1, LinesOnToday(cut)));

        cut.Render(p => p.Add(c => c.LoadFollowed, (Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<TestCalItem>>>?)null));

        cut.WaitForAssertion(() => Assert.Equal(2, LinesOnToday(cut)));
    }

    [Fact]
    public async Task WithoutALoaderForFollowed_TheSourceIsNotOffered()
    {
        var today = StudioToday;
        TestCalItem[] items =
        [
            Class("Teach", today, "hatha") with { RoleValue = CalendarEventRole.Teaching },
            Class("Go", today, "hatha") with { RoleValue = CalendarEventRole.Attending },
        ];
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items)));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        Assert.Empty(cut.FindAll(".ff-row .ff-pill[data-category='source']"));
        Assert.Empty(cut.FindAll(".ff-row .ff-pill[data-category='role']"));
        Assert.Equal(2, LinesOnToday(cut));
    }

    [Fact]
    public async Task ACalendarWithNoOwnRelationsAtAll_StillShowsTheFollowedClasses_AndOffersTheSource()
    {
        var calls = new List<int>();
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([]))
            .Add(c => c.LoadFollowed, (_, _) =>
            {
                calls.Add(1);
                return Task.FromResult<IReadOnlyList<TestCalItem>>([FollowedClass("Yin", StudioToday)]);
            }));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        Assert.Single(calls);
        Assert.NotNull(cut.Find(".ff-row .ff-pill[data-category='source']"));
        cut.WaitForAssertion(() => Assert.Equal(1, LinesOnToday(cut)));
    }

    [Fact]
    public async Task FormatFilter_OffersTheFormatsTheWindowCarries_AndNarrowsByThem()
    {
        var today = StudioToday;
        TestCalItem[] items =
        [
            Class("Hall", today, "hatha"),
            Class("Room", today, "hatha") with { FormatValue = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online },
            Class("Both", today, "hatha") with { FormatValue = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid },
        ];
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items)));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);
        Assert.Equal(3, LinesOnToday(cut));

        await cut.InvokeAsync(() => cut.Find(".ff-row .ff-pill[data-category='format']").Click());
        Assert.Equal(3, cut.FindAll(".ff-pop [role='checkbox']").Count);
        await cut.InvokeAsync(() => cut.FindAll(".ff-pop [role='checkbox']")[0].Click());
        Assert.Equal(1, LinesOnToday(cut));

        await cut.InvokeAsync(() => cut.Find(".ff-reset").Click());
        Assert.Equal(3, LinesOnToday(cut));
    }

    [Fact]
    public async Task FormatFilter_IsNotOffered_WhenTheWindowIsOneFormat()
    {
        var today = StudioToday;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([Class("A", today, "hatha"), Class("B", today, "vinyasa")])));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        Assert.Empty(cut.FindAll(".ff-row .ff-pill[data-category='format']"));
    }

    // ── #8201 C6b — the phone calendar's classes by day (board CalendarMonth): the day word left, the date at the right edge, no « · » between them ──

    // ── Owner 2026-10-22 (1.1–1.3; boards CalendarMonth / CalendarMonthEmpty «день без занять»): ONE day under the phone's grid, the selected one; a tap selects ──

    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderPhoneMonth(bool creator, params TestCalItem[] items)
    {
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p =>
        {
            p.Add(c => c.Mode, CalendarMode.Month)
             .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items));
            if (creator)
                p.Add(c => c.Role, CalendarRole.Creator).Add(c => c.CreateHref, "/admin/schedule/new");
        }));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-bydays").Count > 0);
        await cut.InvokeAsync(() => cut.Instance.PhoneWidth(true));
        return cut;
    }

    // A day of the month on screen other than today: tomorrow, or yesterday on the last day of the month.
    private static DateOnly AnotherDayOfThisMonth() => StudioToday.Day < DateTime.DaysInMonth(StudioToday.Year, StudioToday.Month) ? StudioToday.AddDays(1) : StudioToday.AddDays(-1);

    private static AngleSharp.Dom.IElement DayCellOf(IRenderedComponent<FlowCalendar<TestCalItem>> cut, DateOnly day) =>
        cut.FindAll(".fcal-cell").Single(c => !c.ClassList.Contains("fcal-cell--other") && c.QuerySelector(".fcal-cell-num")!.TextContent.Trim() == day.Day.ToString());

    [Fact]
    public async Task PhoneByDay_ListsOnlyTheSelectedDay_TodayByDefault_HeadedWithItsWordAndDate_AsTwoParts()
    {
        var other = AnotherDayOfThisMonth();
        var cut = await RenderPhoneMonth(false, MakeItem("Alpha class", StudioToday), MakeItem("Beta class", other));

        var section = Assert.Single(cut.FindAll(".fcal-byday"));
        Assert.Equal(Localize("Calendar.Today"), section.QuerySelector(".fcal-byday-word")!.TextContent.Trim());
        Assert.DoesNotContain("·", section.QuerySelector(".fcal-byday-hdr")!.TextContent);
        Assert.False(string.IsNullOrWhiteSpace(section.QuerySelector(".fcal-byday-date")!.TextContent));
        Assert.Contains("Alpha class", section.TextContent);
        Assert.DoesNotContain("Beta class", cut.Find(".fcal-bydays").TextContent);
    }

    [Fact]
    public async Task PhoneMonth_TappingADay_SelectsIt_AndTheListIsThatDays_AndASecondTapDoesNotUnselect()
    {
        var other = AnotherDayOfThisMonth();
        var cut = await RenderPhoneMonth(false, MakeItem("Alpha class", StudioToday), MakeItem("Beta class", other));

        await cut.InvokeAsync(() => DayCellOf(cut, other).Click());

        var section = Assert.Single(cut.FindAll(".fcal-byday"));
        Assert.Contains("Beta class", section.TextContent);
        Assert.DoesNotContain("Alpha class", cut.Find(".fcal-bydays").TextContent);
        Assert.Single(cut.FindAll(".fcal-cell--pick"));
        Assert.Contains("fcal-cell--pick", DayCellOf(cut, other).ClassList);
        Assert.DoesNotContain("fcal-cell--pick", DayCellOf(cut, StudioToday).ClassList);

        await cut.InvokeAsync(() => DayCellOf(cut, other).Click());

        Assert.Contains("Beta class", Assert.Single(cut.FindAll(".fcal-byday")).TextContent);
        Assert.Single(cut.FindAll(".fcal-cell--pick"));
    }

    // 1.2: today is its own state; the picked day is another; picking today is a third (the stylesheet draws them — here the classes that say which is which).
    [Fact]
    public async Task PhoneMonth_TodayAndThePickedDay_AreTwoDifferentCells_WhenThePickIsElsewhere_AndOneWhenItIsToday()
    {
        var other = AnotherDayOfThisMonth();
        var cut = await RenderPhoneMonth(false, MakeItem("Alpha class", StudioToday));

        Assert.Contains("fcal-cell--pick", DayCellOf(cut, StudioToday).ClassList);
        Assert.Contains("fcal-cell--today", DayCellOf(cut, StudioToday).ClassList);

        await cut.InvokeAsync(() => DayCellOf(cut, other).Click());

        var today = DayCellOf(cut, StudioToday);
        Assert.Contains("fcal-cell--today", today.ClassList);
        Assert.DoesNotContain("fcal-cell--pick", today.ClassList);
        Assert.Contains("fcal-cell-num--today", today.QuerySelector(".fcal-cell-num")!.ClassList);
        Assert.Contains("fcal-cell--pick", DayCellOf(cut, other).ClassList);
        Assert.DoesNotContain("fcal-cell--today", DayCellOf(cut, other).ClassList);
    }

    [Fact]
    public async Task PhoneMonth_ADayBeforeToday_IsMarkedPast_Today_IsNot()
    {
        if (StudioToday.Day == 1) return;
        var cut = await RenderPhoneMonth(false, MakeItem("Alpha class", StudioToday));

        Assert.Contains("fcal-cell--past", DayCellOf(cut, StudioToday.AddDays(-1)).ClassList);
        Assert.DoesNotContain("fcal-cell--past", DayCellOf(cut, StudioToday).ClassList);
    }

    [Fact]
    public async Task PhoneMonth_ADayOfAnotherMonth_CannotBeSelectedOnThePhone()
    {
        var cut = await RenderPhoneMonth(false, MakeItem("Alpha class", StudioToday));
        var muted = cut.FindAll(".fcal-cell--other").FirstOrDefault();
        if (muted is null) return;

        await cut.InvokeAsync(() => muted.Click());

        Assert.Single(cut.FindAll(".fcal-cell--pick"));
        Assert.Contains("fcal-cell--pick", DayCellOf(cut, StudioToday).ClassList);
    }

    // Board CalendarMonthCompact (D52-C9): every selected day has the round «+» in its header for whoever may create — with classes or without — and it opens the form on THAT date.
    [Fact]
    public async Task PhoneMonth_AnEmptyDay_HasTheRoundKey_AndOneLine_AndNoButtonRow()
    {
        var cut = await RenderPhoneMonth(true);

        var dayName = StudioToday.ToString("d MMMM", System.Globalization.CultureInfo.CurrentUICulture);
        // D52-C9 / C1 (#10095): the phrase names the date — «14 листопада занять немає», not «Занять немає».
        Assert.Equal(string.Format(Localize("Calendar.PhoneDayEmpty.Line"), dayName), cut.Find(".fcal-pstate--day .fcal-pstate-sub").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fcal-pstate-btn"));
        Assert.Equal(string.Format(Localize("Calendar.PhoneDay.NewClassOn"), dayName), cut.Find(".fcal-byday-add").GetAttribute("aria-label"));

        await cut.InvokeAsync(() => cut.Find(".fcal-byday-add").Click());

        Assert.EndsWith($"/admin/schedule/new?date={StudioToday:yyyy-MM-dd}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task PhoneMonth_ADayWithClasses_HasItsHeader_AndTheRoundKey_AndNoEmptyBlock()
    {
        var cut = await RenderPhoneMonth(true, MakeItem("Alpha class", StudioToday));

        Assert.Single(cut.FindAll(".fcal-byday-hdr"));
        Assert.Single(cut.FindAll(".fcal-byday-hdr .fcal-byday-add"));
        Assert.Empty(cut.FindAll(".fcal-pstate--day"));
    }

    [Fact]
    public async Task PhoneMonth_ADay_OfSomeoneWhoCannotCreate_HasNoKey()
    {
        var cut = await RenderPhoneMonth(false);

        var dayName = StudioToday.ToString("d MMMM", System.Globalization.CultureInfo.CurrentUICulture);
        Assert.Equal(string.Format(Localize("Calendar.PhoneDayEmpty.Line"), dayName), cut.Find(".fcal-pstate-sub").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".fcal-byday-hdr"));
        Assert.Empty(cut.FindAll(".fcal-byday-add"));
    }

    // A class cannot start in the past, so a day before today has the header but no key.
    [Fact]
    public async Task PhoneMonth_APastDay_HasNoKey()
    {
        if (StudioToday.Day == 1) return;
        var cut = await RenderPhoneMonth(true, MakeItem("Alpha class", StudioToday));

        await cut.InvokeAsync(() => DayCellOf(cut, StudioToday.AddDays(-1)).Click());

        Assert.NotEmpty(cut.FindAll(".fcal-pstate--day"));
        Assert.NotEmpty(cut.FindAll(".fcal-byday-hdr"));
        Assert.Empty(cut.FindAll(".fcal-byday-add"));
    }

    // ── #8201 C6d — the phone month's Loading / Error / Empty (boards CalendarMonthLoading / -Error / -Empty) ──

    [Fact]
    public async Task PhoneMonth_WhileLoading_KeepsTheGrid_AndDrawsSixSkeletonRows()
    {
        var release = new TaskCompletionSource<IReadOnlyList<TestCalItem>>();
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => release.Task));

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll(".fcal-pstate-skel-row").Count));
        Assert.Equal("true", cut.Find(".fcal-grid").GetAttribute("aria-busy"));
        Assert.True(cut.FindAll(".fcal-cell").Count >= 28, "the month's own dates are drawn while it loads");
        Assert.Empty(cut.FindAll(".fcal-dot"));
        Assert.Empty(cut.FindAll(".fcal-pstate"));

        release.SetResult([]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate-skel").Count == 0);
    }

    [Fact]
    public async Task PhoneMonth_WhenTheLoadFails_KeepsTheGrid_SaysSo_AndRetryLoadsAgain()
    {
        var calls = 0;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => ++calls == 1
                ? Task.FromException<IReadOnlyList<TestCalItem>>(new InvalidOperationException("down"))
                : Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Class", StudioToday)])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate[role='alert']").Count > 0);

        Assert.Equal(Localize("Calendar.PhoneError.Title"), cut.Find(".fcal-pstate-title").TextContent.Trim());
        Assert.True(cut.FindAll(".fcal-cell").Count >= 28, "the grid stays under the error");

        await cut.InvokeAsync(() => cut.Find(".fcal-pstate-btn--take").Click());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate").Count == 0);
        Assert.Equal(2, calls);
    }

    // ── #13409 — the same two states from 768 px (boards DeskCalMonthLoading / DeskCalMonthError); the stylesheet picks the width. ──

    [Fact]
    public async Task DeskMonth_WhileLoading_DrawsBarsInTheMonthsCells_AndKeepsTheToolbar()
    {
        var release = new TaskCompletionSource<IReadOnlyList<TestCalItem>>();
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => release.Task));

        var days = DateTime.DaysInMonth(StudioToday.Year, StudioToday.Month);
        cut.WaitForAssertion(() => Assert.Equal(days, cut.FindAll(".fcal-cell-bars").Count));
        Assert.Empty(cut.FindAll(".fcal-cell--other .fcal-cell-bars"));
        Assert.Single(cut.FindAll(".fcal-filter-row.fcal-filter-row--state"));
        // A label on an element with no role is not announced.
        Assert.Equal("group", cut.Find(".fcal-grid").GetAttribute("role"));

        release.SetResult([]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell-bars").Count == 0);
        Assert.Empty(cut.FindAll(".fcal-filter-row--state"));
    }

    [Fact]
    public async Task DeskMonth_WhenTheLoadFails_SaysSoAboveTheGrid_AndRetryLoadsAgain()
    {
        var calls = 0;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => ++calls == 1
                ? Task.FromException<IReadOnlyList<TestCalItem>>(new InvalidOperationException("down"))
                : Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-dstate[role='alert']").Count == 1);

        Assert.Equal(Localize("Calendar.PhoneError.Title"), cut.Find(".fcal-dstate-title").TextContent.Trim());
        Assert.NotNull(cut.Find(".fcal-dstate + .fcal-grid"));

        await cut.InvokeAsync(() => cut.Find(".fcal-dstate-btn").Click());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-dstate").Count == 0);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task PhoneMonth_WithAClass_IsNotEmpty()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Class", StudioToday)])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-byday").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-pstate"));
    }

    // Boards CalendarMonth / CalendarMonthEmpty: the muted days of the neighbouring months carry no dots, a class on them or not.
    [Fact]
    public async Task PhoneMonth_DaysOutsideTheMonth_CarryNoDots_ADayInsideDoes()
    {
        var first = new DateOnly(StudioToday.Year, StudioToday.Month, 1);
        // The grid shows the days around the month only when the month does not fill whole weeks, so BOTH neighbours are offered and whichever is drawn must stay dotless.
        var before = first.AddDays(-1);
        var after = first.AddMonths(1);
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(
                [MakeItem("Inside", first) with { RoleValue = CalendarEventRole.Teaching }, MakeItem("Before", before) with { RoleValue = CalendarEventRole.Teaching },
                 MakeItem("After", after) with { RoleValue = CalendarEventRole.Teaching }]))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-dots .fcal-dot").Count > 0);

        Assert.Single(cut.FindAll(".fcal-dots .fcal-dot"));
        Assert.Empty(cut.FindAll(".fcal-cell--other .fcal-dot"));
    }

    // Board CalendarMonthCompact (D52-C9): the key of the dots is drawn under the grid in one line whether or not «Стежу» is on — four kinds, none of them hidden.
    [Fact]
    public async Task PhoneMonth_DrawsTheFourKindLegend_WithoutFollowing()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-plegend").Count > 0);

        Assert.Equal(4, cut.FindAll(".fcal-plegend .fcal-plegend-item").Count);
    }

    // ── #8266 — the author's requests and drafts (board MyRequestsCalendar) ──

    private void MyRequestsOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(ReleaseFlags.CalendarMyRequests));

    private static FlowOS.Web.Scheduling.MyRequestRow RequestRow(
        FlowOS.Web.Scheduling.MyRequestKind kind, string title, DateTimeOffset? start, DateTimeOffset updated, string studio = "Studio Rukh") =>
        new(Guid.NewGuid(), kind, title, studio, start, updated);

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderPhoneWithRequests(
        TestCalItem[] items, Func<Task<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>>? load) =>
        Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items))
            .Add(c => c.LoadMyRequests, load));

    [Fact]
    public async Task PhoneMonth_APendingRequest_DrawsARingOnItsDay_AndADashedChipRowAmongTheClasses()
    {
        MyRequestsOn();
        var morning = MakeItem("Morning hatha", StudioToday);
        var request = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Pending, "Evening vinyasa", morning.StartUtc.AddHours(3), morning.StartUtc);
        var cut = RenderPhoneWithRequests([morning], () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([request]));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-req").Count > 0);

        Assert.Single(cut.FindAll(".fcal-cell--pick .fcal-dot--request"));
        var row = Assert.Single(cut.FindAll(".fcal-req"));
        Assert.Equal(Localize("Calendar.MyRequests.Pending"), row.QuerySelector(".fcal-req-chip")!.TextContent.Trim());
        Assert.Contains("Evening vinyasa", row.TextContent);
        Assert.Contains("Studio Rukh", row.QuerySelector(".fcal-req-s")!.TextContent);
        // The class comes first, the request after it: they are ordered by their start.
        var order = cut.FindAll(".fcal-byday > *").Select(e => e.TextContent).ToList();
        Assert.True(order.FindIndex(t => t.Contains("Morning hatha")) < order.FindIndex(t => t.Contains("Evening vinyasa")));
    }

    [Fact]
    public async Task PhoneMonth_ADayWithOnlyARequest_IsNotAnEmptyDay()
    {
        MyRequestsOn();
        var start = new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 10, 0, 0, TimeSpan.Zero);
        var cut = RenderPhoneWithRequests(
            [], () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Draft, "Back yoga", start, start)]));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-req").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-pstate--day"));
        Assert.Equal(Localize("Calendar.MyRequests.Draft"), cut.Find(".fcal-req-chip").TextContent.Trim());
    }

    [Fact]
    public async Task PhoneMonth_UndatedDrafts_SitInTheGroupNoDate_NewestSavedFirst_WithTheNote()
    {
        MyRequestsOn();
        var older = new DateTimeOffset(2026, 10, 10, 9, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
        var cut = RenderPhoneWithRequests(
            [MakeItem("Class", StudioToday)],
            () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>(
            [
                RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Draft, "Older draft", null, older),
                RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Draft, "Newer draft", null, newer),
            ]));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-req").Count == 2);

        var group = cut.FindAll(".fcal-byday").Last();
        Assert.Equal(Localize("Calendar.MyRequests.Undated"), group.QuerySelector(".fcal-byday-word")!.TextContent.Trim());
        var titles = group.QuerySelectorAll(".fcal-req-n").Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(["Newer draft", "Older draft"], titles);
        Assert.All(group.QuerySelectorAll(".fcal-req-t"), t => Assert.Equal("—", t.TextContent.Trim()));
        // The header names the newest save; the draft saved on another day names its own.
        Assert.Contains("12", group.QuerySelector(".fcal-byday-date")!.TextContent);
        Assert.Contains("10", group.QuerySelectorAll(".fcal-req-s")[1].TextContent);
        Assert.DoesNotContain("10", group.QuerySelectorAll(".fcal-req-s")[0].TextContent.Replace("Studio Rukh", string.Empty));
        Assert.Single(cut.FindAll(".fcal-req-note"));
        Assert.Empty(cut.FindAll(".fcal-dot--request"));
    }

    // #8518 (board HostingRequestAuthor) — a PENDING request opens its own sheet: with a handler the row is a button-like row that reports the row; without one it stays a plain row (a row that opens nothing must not look like it does).
    [Fact]
    public async Task PhoneMonth_APendingRow_IsAButtonThatOpensItsSheet_WhenTheHostHandlesIt()
    {
        MyRequestsOn();
        var start = new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 10, 0, 0, TimeSpan.Zero);
        var pending = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Pending, "Evening vinyasa", start.AddHours(8), start);
        FlowOS.Web.Scheduling.MyRequestRow? opened = null;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([]))
            .Add(c => c.LoadMyRequests, () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([pending]))
            .Add(c => c.OnOpenRequest, EventCallback.Factory.Create<FlowOS.Web.Scheduling.MyRequestRow>(this, row => opened = row)));

        await cut.WaitForStateAsync(() => cut.FindAll("div.fcal-req[role=button]").Count == 1);

        await cut.InvokeAsync(() => cut.Find("div.fcal-req[role=button]").Click());
        Assert.Equal(pending, opened);
        Assert.Empty(cut.FindAll("div.fcal-req:not([role=button])"));

        // The keyboard opens it as a button does: Enter yes, another key no.
        opened = null;
        await cut.InvokeAsync(() => cut.Find("div.fcal-req[role=button]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "a" }));
        Assert.Null(opened);
        await cut.InvokeAsync(() => cut.Find("div.fcal-req[role=button]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" }));
        Assert.Equal(pending, opened);
    }

    // The negative half: the same row with no handler is a plain row, and a DRAFT is still the link to the wizard, never this button.
    [Fact]
    public async Task PhoneMonth_APendingRow_WithNoHandler_IsAPlainRow_AndADraftIsNeverTheSheetButton()
    {
        MyRequestsAndWizardOn();
        var start = new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 10, 0, 0, TimeSpan.Zero);
        var draft = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Draft, "Back yoga", start, start);
        var pending = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Pending, "Evening vinyasa", start.AddHours(8), start);
        var withoutHandler = RenderPhoneWithRequests([], () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([draft, pending]));
        await withoutHandler.WaitForStateAsync(() => withoutHandler.FindAll(".fcal-req").Count == 2);
        Assert.Empty(withoutHandler.FindAll("[role=button].fcal-req"));
        Assert.Single(withoutHandler.FindAll("div.fcal-req"));

        var withHandler = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([]))
            .Add(c => c.LoadMyRequests, () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([draft, pending]))
            .Add(c => c.OnOpenRequest, EventCallback.Factory.Create<FlowOS.Web.Scheduling.MyRequestRow>(this, _ => { })));
        await withHandler.WaitForStateAsync(() => withHandler.FindAll(".fcal-req").Count == 2);
        Assert.Single(withHandler.FindAll("div.fcal-req[role=button]"));
        Assert.Single(withHandler.FindAll("a.fcal-req"));
    }

    // The host bumps RequestsVersion when the author withdrew a request: the requests are read again, and the withdrawn row leaves the list.
    [Fact]
    public async Task PhoneMonth_ABumpedRequestsVersion_ReadsTheRequestsAgain()
    {
        MyRequestsOn();
        var start = new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 10, 0, 0, TimeSpan.Zero);
        var pending = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Pending, "Evening vinyasa", start.AddHours(8), start);
        var gone = false;
        Func<Task<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>> load = () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>(gone ? [] : [pending]);
        IReadOnlyList<TestCalItem> items = [];
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<TestCalItem>>> loadItems = (_, _) => Task.FromResult(items);
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month).Add(c => c.LoadItems, loadItems).Add(c => c.LoadMyRequests, load).Add(c => c.RequestsVersion, 0));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-req").Count == 1);

        gone = true;
        cut.Render(p => p.Add(c => c.Mode, CalendarMode.Month).Add(c => c.LoadItems, loadItems).Add(c => c.LoadMyRequests, load).Add(c => c.RequestsVersion, 1));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-req").Count == 0);
    }

    // The control: the request flag off — nothing of it is drawn and the reader is not even asked.
    [Fact]
    public async Task PhoneMonth_WithTheRequestFlagOff_DrawsNothing_AndDoesNotRead()
    {
        var reads = 0;
        var start = new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 10, 0, 0, TimeSpan.Zero);
        var cut = RenderPhoneWithRequests(
            [MakeItem("Class", StudioToday)],
            () =>
            {
                reads++;
                return Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Pending, "Hidden", start, start)]);
            });
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-byday").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-req"));
        Assert.Empty(cut.FindAll(".fcal-dot--request"));
        Assert.Equal(0, reads);
    }

    private void MyRequestsAndWizardOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(ReleaseFlags.CalendarMyRequests));

    // #8266 c — a draft opens the wizard on «Перевірка»; a pending request opens nothing (the board draws no card for it) and so stays a plain row.
    [Fact]
    public async Task PhoneMonth_ADraftRow_IsALinkToTheWizard_APendingRowIsNot_AndTheNoteSaysWhatATapDoes()
    {
        MyRequestsAndWizardOn();
        var start = new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 10, 0, 0, TimeSpan.Zero);
        var draft = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Draft, "Back yoga", start, start);
        var pending = RequestRow(FlowOS.Web.Scheduling.MyRequestKind.Pending, "Evening vinyasa", start.AddHours(8), start);
        var cut = RenderPhoneWithRequests([], () => Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>([draft, pending]));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-req").Count == 2);

        var link = Assert.Single(cut.FindAll("a.fcal-req"));
        Assert.Equal($"/admin/schedule/new?draft={draft.Id}", link.GetAttribute("href"));
        Assert.Contains("Back yoga", link.TextContent);
        var plain = Assert.Single(cut.FindAll("div.fcal-req"));
        Assert.Contains("Evening vinyasa", plain.TextContent);
        Assert.Equal(Localize("Calendar.MyRequests.NoteTap"), cut.Find(".fcal-req-note").TextContent.Trim());
    }

    [Fact]
    public async Task PhoneMonth_WhenTheRequestsCannotBeRead_TheMonthSaysSo_NotThatThereAreNone()
    {
        MyRequestsOn();
        var cut = RenderPhoneWithRequests(
            [MakeItem("Class", StudioToday)],
            () => Task.FromException<IReadOnlyList<FlowOS.Web.Scheduling.MyRequestRow>>(new InvalidOperationException("down")));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate[role='alert']").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-req"));
    }

    // ── #8201 C6e — the phone week (board Calendar): the strip of seven days over the classes by day ──

    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderPhoneWeek(params TestCalItem[] items)
    {
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wstrip-day").Count > 0);
        return cut;
    }

    // #8258 (boards Calendar): a class in the phone week's by-day list is the one-line class row — no card, no avatar — and a tap opens the class.
    [Fact]
    public async Task PhoneWeek_ByDayList_IsTheOneLineClassRow_AndATapOpensTheClass()
    {
        TestCalItem? opened = null;
        var item = MakeItem("Class", StudioToday);
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([item]))
            .Add(c => c.OnItemSelected, EventCallback.Factory.Create<TestCalItem>(this, picked => opened = picked))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item .cr").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-week-item .fc-card"));
        Assert.Empty(cut.FindAll(".fcal-week-item .cdr-av"));

        await cut.InvokeAsync(() => cut.Find(".fcal-week-item .cr").Click());
        Assert.Equal(item, opened);
    }

    // #7321 (D13-A9): the phone week is the list scrolled to today — once per loaded week, aimed at today's group.
    [Fact]
    public async Task PhoneWeek_ScrollsToToday_OncePerLoadedWeek()
    {
        var cut = await RenderPhoneWeek(MakeItem("Class", StudioToday));

        cut.WaitForAssertion(() => Assert.Single(CalendarModule.Invocations["scrollWeekToToday"]));
        var call = CalendarModule.Invocations["scrollWeekToToday"].Single();
        Assert.Equal($"fcal-wd-{StudioToday:yyyy-MM-dd}", call.Arguments[1]);

        await cut.InvokeAsync(() => cut.Find(".fcal-wstrip-day").Click());
        Assert.Single(CalendarModule.Invocations["scrollWeekToToday"]);
    }

    // ── Owner 2026-10-22 (1.6; boards CalendarWeekLoading / -Error / -Empty): the strip of the seven days stays, and ONE of three under it ──

    [Fact]
    public async Task PhoneWeek_WhileLoading_KeepsTheStrip_AndDrawsTwoDaysOfSkeleton()
    {
        var release = new TaskCompletionSource<IReadOnlyList<TestCalItem>>();
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => release.Task));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcal-pstate-skel--week")));
        Assert.Equal(7, cut.FindAll(".fcal-wstrip-day").Count);
        Assert.Empty(cut.FindAll(".fcal-wstrip-dot--on"));
        Assert.Single(cut.FindAll(".fcal-wstrip-day--sel"));
        Assert.Equal(2, cut.FindAll(".fcal-pwk-hdr").Count);
        Assert.Equal(5, cut.FindAll(".fcal-pstate-skel--week .fcal-pstate-skel-row").Count);

        release.SetResult([]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate-skel--week").Count == 0);
    }

    [Fact]
    public async Task PhoneWeek_WhenTheLoadFails_KeepsTheStrip_SaysSo_AndRetryLoadsAgain()
    {
        var calls = 0;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => ++calls == 1
                ? Task.FromException<IReadOnlyList<TestCalItem>>(new InvalidOperationException("down"))
                : Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Class", StudioToday)])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate--week[role='alert']").Count > 0);

        Assert.Equal(Localize("Calendar.PhoneError.Title"), cut.Find(".fcal-pstate--week .fcal-pstate-title").TextContent.Trim());
        Assert.Equal(7, cut.FindAll(".fcal-wstrip-day").Count);

        await cut.InvokeAsync(() => cut.Find(".fcal-pstate--week .fcal-pstate-btn--take").Click());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate--week").Count == 0);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task PhoneWeek_WithNoClasses_SaysSo_AndOffersAClassToACreator_OnTheFirstDayNotInThePast()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate--week").Count > 0);

        Assert.Equal(Localize("Calendar.PhoneWeekEmpty.Title"), cut.Find(".fcal-pstate--week .fcal-pstate-title").TextContent.Trim());
        Assert.Equal(Localize("Calendar.PhoneWeekEmpty.HintCreate"), cut.Find(".fcal-pstate--week .fcal-pstate-sub").TextContent.Trim());
        Assert.Equal(7, cut.FindAll(".fcal-wstrip-day").Count);
        Assert.Empty(cut.FindAll(".fcal-pstate--week[role='alert']"));

        await cut.InvokeAsync(() => cut.Find(".fcal-pstate--week .fcal-pstate-btn--take").Click());

        // The week on screen is this one, so the first day a class can still start on is today.
        Assert.EndsWith($"/admin/schedule/new?date={StudioToday:yyyy-MM-dd}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task PhoneWeek_WithNoClasses_ForSomeoneWhoCannotCreate_OnlySaysToGoToAnotherWeek()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate--week").Count > 0);

        Assert.Equal(Localize("Calendar.PhoneWeekEmpty.Hint"), cut.Find(".fcal-pstate--week .fcal-pstate-sub").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fcal-pstate--week .fcal-pstate-btn"));
    }

    private void QuietRequestOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(ReleaseFlags.CalendarQuietRequest));

    [Fact]
    public async Task QuietRequest_EmptyWeekOfAStudent_IsOneQuietLine_NoHeadingNoButtonNoLink()
    {
        QuietRequestOn();
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-pstate--week").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-pstate--week .fcal-pstate-title"));
        Assert.Empty(cut.FindAll(".fcal-pstate--week .fcal-pstate-btn"));
        Assert.Equal(Localize("Calendar.PhoneWeekEmpty.Title"), cut.Find(".fcal-pstate--week .fcal-pstate-sub").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fcal-pstate--week a"));
        Assert.Single(cut.FindAll(".fcal-quiet-desk"));
        Assert.Empty(cut.FindAll(".fcal-quiet-desk a"));
    }

    // #13128 — the student's request is a key of the page's actions, in the week and in the month alike, and nothing else of the calendar changes with it.
    [Theory]
    [InlineData(CalendarMode.Week)]
    [InlineData(CalendarMode.Month)]
    public async Task SeekKey_AStudentWithAHref_GetsTheRequestKey_InBothViews_LeftOfTheSwitch(CalendarMode mode)
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, mode)
            .Add(c => c.SeekRequestHref, "/calendar?seek=request")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-shell").Count > 0);

        var key = Assert.Single(cut.FindAll(".fcal-head-acts a.fha-cell"));
        Assert.Equal("/calendar?seek=request", key.GetAttribute("href"));
        Assert.Equal(Localize("Feed.HeadSeek"), key.QuerySelector(".fha-label")!.TextContent.Trim());
        Assert.Contains("fcal-shell--seek-key", cut.Find(".fcal-shell").ClassName);
    }

    [Fact]
    public async Task SeekKey_WithNoHref_OrForACreator_IsNotDrawn_AndACreatorKeepsHerOwnKey()
    {
        var none = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await none.WaitForStateAsync(() => none.FindAll(".fcal-shell").Count > 0);
        Assert.Empty(none.FindAll(".fcal-head-acts"));
        Assert.DoesNotContain("fcal-shell--seek-key", none.Find(".fcal-shell").ClassName);

        var creator = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.SeekRequestHref, "/calendar?seek=request")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await creator.WaitForStateAsync(() => creator.FindAll(".fcal-shell").Count > 0);
        Assert.Empty(creator.FindAll(".fcal-head-acts a[href*='seek=']"));
        Assert.Single(creator.FindAll(".fcal-head-acts .fha-cell--create"));
        Assert.DoesNotContain("fcal-shell--seek-key", creator.Find(".fcal-shell").ClassName);
    }

    [Fact]
    public async Task Nearby_ATeachersClassNearby_JoinsTheWeekWithTheGreyWord_AndAnOwnClassIsNotDoubled()
    {
        QuietRequestOn();
        var own = MakeItem("Own", StudioToday);
        var near = MakeItem("Nearby", StudioToday);
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.ShowSources, true)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([own]))
            .Add(c => c.LoadNearby, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([own, near with { SourceValue = CalendarEventSource.Nearby }])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item").Count > 0);

        Assert.Equal(2, cut.FindAll(".fcal-week-item").Count);
        Assert.Single(cut.FindAll(".csm--nearby"));
        Assert.Empty(cut.FindAll(".fcal-pstate--week"));
    }

    // #10655, board CalendarWeekMixed: the dot before the time is the person's own role, ♡ after the title is a followed teacher or space.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Week_TheRowTellsTheRoleByADotAndAFollowedOneByAHeart_OnlyWithTheMixedList(bool mixed)
    {
        if (mixed) QuietRequestOn();
        var teach = MakeItem("Teach", StudioToday) with { RoleValue = CalendarEventRole.Teaching };
        var followed = MakeItem("Followed", StudioToday) with { RoleValue = CalendarEventRole.Following, SourceValue = CalendarEventSource.FollowedTeacher };
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.ShowSources, true)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([teach, followed]))
            .Add(c => c.LoadNearby, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item").Count > 0);

        var week = cut.Find(".fcal-week");
        Assert.Equal(mixed ? 1 : 0, week.QuerySelectorAll(".cr-dot--teaching").Length);
        Assert.Equal(mixed ? 2 : 0, week.QuerySelectorAll(".cr-dot").Length);
        Assert.Equal(mixed ? 1 : 0, week.QuerySelectorAll(".cr-fav").Length);
        Assert.Equal(mixed ? 0 : 1, week.QuerySelectorAll(".csm--following").Length);
    }

    [Fact]
    public async Task Nearby_InTheMonth_HasNoRoleDot_AndTheLegendSaysSo()
    {
        QuietRequestOn();
        var near = MakeItem("Nearby", StudioToday);
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.ShowSources, true)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([]))
            .Add(c => c.LoadNearby, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([near with { SourceValue = CalendarEventSource.Nearby }])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-ev").Count > 0);

        var row = Assert.Single(cut.FindAll(".fcal-ev"));
        Assert.Contains("fcal-ev--nearby", row.ClassList);
        Assert.Single(row.QuerySelectorAll(".fcal-ev-dot--nearby"));
        Assert.Empty(row.QuerySelectorAll(".fcal-ev-dot--none"));
        Assert.Single(cut.FindAll(".fcal-roles-item--nearby"));
    }

    [Fact]
    public async Task QuietRequest_ACreatorKeepsTheButton_AndTheFlagOffKeepsTheOldBlock()
    {
        QuietRequestOn();
        var creator = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await creator.WaitForStateAsync(() => creator.FindAll(".fcal-pstate--week").Count > 0);

        Assert.NotEmpty(creator.FindAll(".fcal-pstate--week .fcal-pstate-btn--take"));
        Assert.Empty(creator.FindAll(".fcal-quiet-link"));
    }

    [Fact]
    public async Task PhoneWeek_WithAClass_DrawsNoStateBlock_AndTheStripHasItsDot()
    {
        var cut = await RenderPhoneWeek(MakeItem("A", StudioToday));

        Assert.Empty(cut.FindAll(".fcal-pstate--week"));
        Assert.Empty(cut.FindAll(".fcal-pstate-skel--week"));
        Assert.NotEmpty(cut.FindAll(".fcal-wstrip-dot--on"));
    }

    private static DateOnly WeekMonday() => StudioToday.AddDays(-(((int)StudioToday.DayOfWeek + 6) % 7));

    [Fact]
    public async Task PhoneWeek_DrawsSevenDays_WithADotOnlyWhereThereAreClasses_AndTodayPicked()
    {
        var cut = await RenderPhoneWeek(MakeItem("A", StudioToday), MakeItem("B", WeekMonday()));

        var days = cut.FindAll(".fcal-wstrip-day");
        Assert.Equal(7, days.Count);
        var withClasses = new[] { StudioToday, WeekMonday() }.Distinct().Count();
        Assert.Equal(withClasses, cut.FindAll(".fcal-wstrip-dot--on").Count);
        var picked = Assert.Single(days, d => d.ClassList.Contains("fcal-wstrip-day--sel"));
        Assert.Equal(StudioToday.Day.ToString(), picked.QuerySelector(".fcal-wstrip-num")!.TextContent.Trim());
    }

    [Fact]
    public async Task PhoneWeek_TappingADay_MovesThePick_AndScrollsToItsClasses_WithoutNavigating()
    {
        var other = WeekMonday() == StudioToday ? StudioToday.AddDays(1) : WeekMonday();
        var cut = await RenderPhoneWeek(MakeItem("A", StudioToday), MakeItem("B", other));

        var uriBefore = Services.GetRequiredService<NavigationManager>().Uri;
        await cut.InvokeAsync(() => cut.FindAll(".fcal-wstrip-day").Single(d => d.QuerySelector(".fcal-wstrip-num")!.TextContent.Trim() == other.Day.ToString()).Click());

        var picked = Assert.Single(cut.FindAll(".fcal-wstrip-day--sel"));
        Assert.Equal(other.Day.ToString(), picked.QuerySelector(".fcal-wstrip-num")!.TextContent.Trim());
        // Scrolling is not navigation: the address does not move and no history entry is made (a fragment NavigateTo left /calendar for /me/feed in the live run).
        Assert.Equal(uriBefore, Services.GetRequiredService<NavigationManager>().Uri);
        var invocation = Assert.Single(CalendarModule.Invocations, i => i.Identifier == "scrollToDay");
        Assert.Equal($"fcal-wd-{other:yyyy-MM-dd}", invocation.Arguments[1]);
    }

    [Fact]
    public async Task PhoneWeek_HeadsEachDayWithItsWordAndDate_AsTwoParts_NotTheOldButton()
    {
        var cut = await RenderPhoneWeek(MakeItem("A", StudioToday));

        var hdr = Assert.Single(cut.FindAll(".fcal-week-byday-hdr"));
        Assert.Equal(Localize("Calendar.Today"), hdr.QuerySelector(".fcal-byday-word")!.TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(hdr.QuerySelector(".fcal-byday-date")!.TextContent));
        Assert.Empty(cut.FindAll(".fcal-week-dayhdr"));
        Assert.Equal($"fcal-wd-{StudioToday:yyyy-MM-dd}", cut.Find(".fcal-week-day").Id);
    }

    private string Localize(string key) =>
        Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()[key].Value;

    // ── #8201 C3 — the month cell of DeskCalMonth: «● 18:30 Назва», three at most, «+N ще»; a role dot; the key of the dots ──

    private static TestCalItem OnTodayAt(string title, int hour, CalendarEventRole? role = null)
    {
        var d = StudioToday;
        // Two days off today, on the side that stays inside the month on screen: «+2» at the end of a month
        // lands in the next one, which the month grid does not draw.
        var offset = d.Day + 2 <= DateTime.DaysInMonth(d.Year, d.Month) ? 2 : -2;
        var start = new DateTimeOffset(d.Year, d.Month, d.Day, hour, 0, 0, TimeSpan.Zero).AddDays(offset);
        return MakeItem(title, DateOnly.FromDateTime(start.UtcDateTime)) with { StartUtc = start, EndUtc = start.AddHours(1), RoleValue = role };
    }

    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderRows(params TestCalItem[] items)
    {
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0 && cut.FindAll(".fcal-ev").Count > 0);
        return cut;
    }

    [Fact]
    public async Task ACell_ListsItsClassesAsRows_TimeThenTitle_ThreeAtMost_ThenPlusNMore()
    {
        var cut = await RenderRows(OnTodayAt("A", 8), OnTodayAt("B", 9), OnTodayAt("C", 10), OnTodayAt("D", 11), OnTodayAt("E", 12));

        var cell = cut.FindAll(".fcal-cell").First(c => c.QuerySelector(".fcal-ev") is not null);
        Assert.Equal(3, cell.QuerySelectorAll(".fcal-ev").Length);
        Assert.Equal(["A", "B", "C"], cell.QuerySelectorAll(".fcal-ev-title").Select(t => t.TextContent.Trim()).ToArray());
        Assert.Matches(@"^\d{2}:\d{2}$", cell.QuerySelector(".fcal-ev-time")!.TextContent.Trim());
        Assert.StartsWith("+2", cell.QuerySelector(".fcal-ev-more")!.TextContent.Trim());   // «+2 ще» in uk, «+2 more» in en
    }

    [Fact]
    public async Task ARowOpensItsClass_WithoutOpeningTheDay()
    {
        var opened = new List<string>();
        var item = OnTodayAt("Opened", 8);
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.OnItemSelected, EventCallback.Factory.Create<TestCalItem>(this, i => opened.Add(i.Title)))
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([item]))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-ev").Count > 0);

        await cut.InvokeAsync(() => cut.Find(".fcal-ev").Click());

        Assert.Equal(["Opened"], opened);
    }

    [Theory]
    [InlineData(CalendarEventRole.Teaching, "fcal-ev-dot--teaching")]
    [InlineData(CalendarEventRole.OwnSpace, "fcal-ev-dot--space")]
    [InlineData(CalendarEventRole.Attending, "fcal-ev-dot--attending")]
    [InlineData(null, "fcal-ev-dot--none")]
    public async Task TheDot_SaysTheRole_AndARowWithNoRoleGetsNoRoleDot(CalendarEventRole? role, string expected)
    {
        var cut = await RenderRows(OnTodayAt("X", 8, role));

        Assert.Contains(expected, cut.Find(".fcal-ev .fcal-ev-dot").ClassName);
    }

    [Fact]
    public async Task TheKeyOfTheDots_IsDrawnOnlyWhenARowCarriesARole()
    {
        var without = await RenderRows(OnTodayAt("X", 8));
        Assert.Empty(without.FindAll(".fcal-roles"));

        var with = await RenderRows(OnTodayAt("X", 8, CalendarEventRole.Teaching));
        Assert.Equal(3, with.FindAll(".fcal-roles .fcal-roles-item").Count);
    }

    // ── #8201 C4 — the week of DeskCalWeek: a time grid, a block per class with its time, one state word and its title ──

    private static TestCalItem InWeek(string title, int dayOffset, int hour, int minutes = 60, int total = 12, int? booked = null)
    {
        var monday = StudioToday.AddDays(-(((int)StudioToday.DayOfWeek + 6) % 7));
        var start = new DateTimeOffset(monday.Year, monday.Month, monday.Day, hour, 0, 0, TimeSpan.Zero).AddDays(dayOffset);
        return MakeItem(title, DateOnly.FromDateTime(start.UtcDateTime)) with { StartUtc = start, EndUtc = start.AddMinutes(minutes), CapacityTotal = total, CapacityBooked = booked };
    }

    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderWeekGrid(params TestCalItem[] items)
    {
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wev").Count == items.Length);
        return cut;
    }

    [Fact]
    public async Task WeekGrid_DrawsSevenDayColumns_AndABlockPerClassInItsDay()
    {
        var cut = await RenderWeekGrid(InWeek("Mon", 0, 8), InWeek("Wed", 2, 18));

        Assert.Equal(7, cut.FindAll(".fcal-wcol").Count);
        Assert.Equal(7, cut.FindAll(".fcal-wgrid-day").Count);
        Assert.Equal(["Mon"], cut.FindAll(".fcal-wcol")[0].QuerySelectorAll(".fcal-wev-title").Select(t => t.TextContent.Trim()).ToArray());
        Assert.Equal(["Wed"], cut.FindAll(".fcal-wcol")[2].QuerySelectorAll(".fcal-wev-title").Select(t => t.TextContent.Trim()).ToArray());
    }

    [Fact]
    public async Task WeekGrid_APlacesABlockByItsStartAndLength_FromTheFirstHour()
    {
        var late = InWeek("Late", 1, 9, minutes: 90);
        var cut = await RenderWeekGrid(late);

        var local = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().ToDisplay(late.StartUtc);
        var block = cut.Find(".fcal-wev");
        Assert.Equal(local.Hour.ToString(System.Globalization.CultureInfo.InvariantCulture), block.GetAttribute("data-top"));   // hours down from 00:00 — the grid draws the whole day — in the studio's time
        Assert.Equal("1.5", block.GetAttribute("data-height"));
        Assert.Null(block.GetAttribute("style"));                  // no inline style (CSP); the module writes it
    }

    [Fact]
    public async Task WeekGrid_OverlappingClasses_ShareTheColumnSideBySide()
    {
        var cut = await RenderWeekGrid(InWeek("One", 3, 10, minutes: 90), InWeek("Two", 3, 10, minutes: 60));

        var blocks = cut.FindAll(".fcal-wev");
        Assert.All(blocks, b => Assert.Equal("50", b.GetAttribute("data-width")));
        Assert.Equal("0", blocks[0].GetAttribute("data-left"));
        Assert.Equal("50", blocks[1].GetAttribute("data-left"));
    }

    [Fact]
    public async Task WeekGrid_ALoneClass_BetweenAnOverlappingPair_KeepsTheFullWidth()
    {
        var cut = await RenderWeekGrid(InWeek("A", 2, 9, minutes: 90), InWeek("B", 2, 9, minutes: 60), InWeek("Lone", 2, 13, minutes: 60));

        var lone = cut.FindAll(".fcal-wev").Single(b => b.QuerySelector(".fcal-wev-title")!.TextContent.Trim() == "Lone");
        Assert.Equal("100", lone.GetAttribute("data-width"));
        Assert.Equal("0", lone.GetAttribute("data-left"));
        Assert.All(cut.FindAll(".fcal-wev").Where(b => b != lone), b => Assert.Equal("50", b.GetAttribute("data-width")));
    }

    [Fact]
    public async Task CreateKey_IsOfferedToACreator_InTheHead_AndOpensTheFormOnToday()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wgrid").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-create"));
        await cut.InvokeAsync(() => cut.Find(".fcal-head-acts .fha-cell--create").Click());

        Assert.EndsWith($"/admin/schedule/new?date={StudioToday:yyyy-MM-dd}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // D52-K5a: the same action stands in the dock's «Дії» column below 1024 px — one list feeds the head's key and the dock.
    [Fact]
    public async Task CreateKey_IsHandedToTheDock_AsTheCreateAction()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wgrid").Count > 0);

        var registered = Services.GetRequiredService<FlowOS.Web.Components.ShellActionsState>().Current;
        Assert.NotNull(registered);
        var action = Assert.Single(registered.Actions);
        Assert.True(action.Create);
        Assert.Equal(Localize("Calendar.Action.CreateShort"), action.HeadLabel);
    }

    [Fact]
    public async Task CreateButton_IsNotOffered_ToAStudent()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wgrid").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-head-acts"));
        Assert.Equal("0", cut.Find(".fcal-wgrid-body").GetAttribute("data-create"));
    }

    [Fact]
    public async Task WeekGrid_APastDayOffersNoHour_AFutureDayAll()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wcol").Count == 7);

        var cols = cut.FindAll(".fcal-wcol");
        var todayIndex = ((int)StudioToday.DayOfWeek + 6) % 7;
        Assert.All(cols.Take(todayIndex), c => Assert.Equal("999", c.GetAttribute("data-from")));
        Assert.All(cols.Skip(todayIndex + 1), c => Assert.Equal("0", c.GetAttribute("data-from")));
        Assert.NotEqual("999", cols[todayIndex].GetAttribute("data-from"));
    }

    [Fact]
    public async Task CreateAt_OpensTheFormOnThatDayAndHour_AndRefusesThePast()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/admin/schedule/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wgrid").Count > 0);
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;

        await cut.InvokeAsync(() => cut.Instance.CreateAt(StudioToday.AddDays(-1).ToString("yyyy-MM-dd"), "11:00"));
        Assert.Equal(before, nav.Uri);

        var future = StudioToday.AddDays(3).ToString("yyyy-MM-dd");
        await cut.InvokeAsync(() => cut.Instance.CreateAt(future, "11:00"));
        Assert.EndsWith($"/admin/schedule/new?date={future}&time=11:00", nav.Uri);
    }

    [Fact]
    public async Task HoursButton_NamesTheAutoInterval_AndTheWeeksClassesDecideIt()
    {
        var cut = await RenderWeekGrid(InWeek("Early", 0, 9), InWeek("Late", 2, 13));

        var label = cut.Find(".fcal-hours").TextContent;
        Assert.Contains("auto", label);
        var scroller = cut.Find(".fcal-wgrid-scroll");
        var from = int.Parse(scroller.GetAttribute("data-vis-start")!, System.Globalization.CultureInfo.InvariantCulture);
        var to = int.Parse(scroller.GetAttribute("data-vis-end")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(to - from >= WeekVisibleHours.MinSpan);
        Assert.Contains($"{from:00}–{to:00}", label);
        Assert.Equal(24, cut.FindAll(".fcal-wgrid-hour").Count);
    }

    [Fact]
    public async Task HoursPopover_OffersAutoAndOwn_AndOwnNamesItsPair()
    {
        var cut = await RenderWeekGrid(InWeek("A", 1, 10));

        await cut.InvokeAsync(() => cut.Find(".fcal-hours").Click());
        Assert.Equal("true", cut.Find(".fcal-hours-opt[role='radio']").GetAttribute("aria-checked"));
        await cut.InvokeAsync(() => cut.Find(".fcal-hours-ownbtn").Click());

        var radios = cut.FindAll(".fcal-hours-pop [role='radio']");
        Assert.Equal("false", radios[0].GetAttribute("aria-checked"));
        Assert.Equal("true", radios[1].GetAttribute("aria-checked"));
        Assert.DoesNotContain("auto", cut.Find(".fcal-hours").TextContent);
        Assert.Contains("07–22", cut.Find(".fcal-hours").TextContent);
        Assert.Equal("7", cut.Find(".fcal-wgrid-scroll").GetAttribute("data-vis-start"));
        Assert.Equal("22", cut.Find(".fcal-wgrid-scroll").GetAttribute("data-vis-end"));
    }

    // ── #10088 — the view switch has two items at every width ──

    private static readonly string[] SwitchItems = ["Week", "Month"];

    private string[] SwitchLabels(IRenderedComponent<FlowCalendar<TestCalItem>> cut) =>
        cut.FindAll(".seg-item").Select(s => s.TextContent.Trim()).ToArray();

    // The phone used to draw «Список · Тиждень · Місяць» until JS reported the width, then drop one and move the grid (measured: 296 px → 178 px, the grid 31 px up). The first frame is now the final one.
    [Fact]
    public async Task Switch_HasWeekAndMonth_OnTheFirstRender_AndWhateverWidthJsReports()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));

        Assert.Equal(SwitchItems, SwitchLabels(cut));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);
        Assert.Equal(SwitchItems, SwitchLabels(cut));

        await cut.InvokeAsync(() => cut.Instance.PhoneWidth(true));
        Assert.Equal(SwitchItems, SwitchLabels(cut));

        await cut.InvokeAsync(() => cut.Instance.PhoneWidth(false));
        Assert.Equal(SwitchItems, SwitchLabels(cut));
        Assert.Empty(cut.FindAll(".fcal-seg--list"));
    }

    [Fact]
    public async Task Switch_WeekAndMonth_ChooseTheView()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("A", StudioToday)])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);
        Assert.Equal("true", cut.FindAll(".seg-item")[1].GetAttribute("aria-checked"));

        await cut.InvokeAsync(() => cut.FindAll(".seg-item")[0].Click());
        Assert.Equal("true", cut.FindAll(".seg-item")[0].GetAttribute("aria-checked"));
        Assert.Empty(cut.FindAll(".fcal-grid"));

        await cut.InvokeAsync(() => cut.FindAll(".seg-item")[1].Click());
        Assert.Equal("true", cut.FindAll(".seg-item")[1].GetAttribute("aria-checked"));
        Assert.NotEmpty(cut.FindAll(".fcal-grid"));
    }

    [Fact]
    public async Task WeekGrid_ARowWithNoRole_IsNeutral_NeverTeaching()
    {
        var cut = await RenderWeekGrid(InWeek("No role", 1, 9));

        Assert.Contains("fcal-wev--none", cut.Find(".fcal-wev").ClassName);
        Assert.DoesNotContain("fcal-wev--teaching", cut.Find(".fcal-wev").ClassName);
    }

    [Fact]
    public async Task WeekGrid_AClassPastMidnight_IsCutAtTheGridsLastLine()
    {
        // 20:30 UTC is 23:30 or 22:30 in the studio; three hours long it runs past midnight either way.
        var late = InWeek("Past midnight", 0, 20, minutes: 180) with { };
        var cut = await RenderWeekGrid(late);

        var block = cut.Find(".fcal-wev");
        var top = double.Parse(block.GetAttribute("data-top")!, System.Globalization.CultureInfo.InvariantCulture);
        var height = double.Parse(block.GetAttribute("data-height")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(top + height <= 24 + 1e-9, $"the block ends at {top + height}, the grid at 24");
    }

    [Fact]
    public async Task WeekGrid_ALateClass_IsOnTheGrid_WhateverTheVisibleHours()
    {
        // 19:00 UTC is 21:00 or 22:00 in the studio, whichever the season; the class ends an hour later, and the grid reaches that line either way.
        var night = InWeek("Night", 0, 19, minutes: 60);
        var cut = await RenderWeekGrid(night);

        var lastLine = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().ToDisplay(night.EndUtc).Hour + (Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().ToDisplay(night.EndUtc).Minute > 0 ? 1 : 0);
        Assert.True(lastLine > 21, "the fixture has to end after the board's last hour");
        Assert.Contains($"{lastLine:00}:00", cut.FindAll(".fcal-wgrid-hour").Select(h => h.TextContent.Trim()));
    }

    [Fact]
    public async Task WeekGrid_ABlockSaysItsStateInOneWord_TheClassRowsWord()
    {
        var cut = await RenderWeekGrid(InWeek("Next", 6, 18, total: 12, booked: 3));

        Assert.Equal("3/12", cut.Find(".fcal-wev-state").TextContent.Trim());
    }

    [Fact]
    public async Task WeekGrid_ABlockOpensItsClass()
    {
        var opened = new List<string>();
        var item = InWeek("Opened", 4, 9);
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.OnItemSelected, EventCallback.Factory.Create<TestCalItem>(this, i => opened.Add(i.Title)))
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([item]))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wev").Count == 1);

        await cut.InvokeAsync(() => cut.Find(".fcal-wev").Click());

        Assert.Equal(["Opened"], opened);
    }

    [Fact]
    public async Task TodayPill_IsNotOfferedWhenPickingARange()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.RangeMode, true)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-today"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task Week_SwipePage_PagesTheWeekLikeTheArrows(int direction)
    {
        static string FirstDay(IRenderedComponent<FlowCalendar<TestCalItem>> c)
            => c.FindAll(".fcal-week-day").FirstOrDefault()?.Id ?? string.Empty;

        async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> Loaded()
        {
            var c = Render<FlowCalendar<TestCalItem>>(p => p
                .Add(x => x.Mode, CalendarMode.Week)
                .Add(x => x.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
            await c.WaitForStateAsync(() => FirstDay(c).Length > 0);
            return c;
        }

        var swipedCut = await Loaded();
        var initialDay = FirstDay(swipedCut);
        await swipedCut.InvokeAsync(() => swipedCut.Instance.SwipePage(direction));
        await swipedCut.WaitForStateAsync(() => FirstDay(swipedCut) != initialDay);

        var arrowCut = await Loaded();
        await arrowCut.FindAll(".fcal-nav-btn")[direction > 0 ? 1 : 0].ClickAsync(new());
        await arrowCut.WaitForStateAsync(() => FirstDay(arrowCut) != initialDay);

        Assert.Equal(FirstDay(arrowCut), FirstDay(swipedCut));
        Assert.NotEqual(initialDay, FirstDay(swipedCut));
    }

    [Fact]
    public async Task Month_PrevNav_TriggersReload()
    {
        int loadCount = 0;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) =>
            {
                loadCount++;
                return Task.FromResult<IReadOnlyList<TestCalItem>>([]);
            }));

        await cut.WaitForStateAsync(() => loadCount >= 1);
        var before = loadCount;

        await cut.FindAll(".fcal-nav-btn").First().ClickAsync(new());
        await cut.WaitForStateAsync(() => loadCount > before);

        Assert.True(loadCount > before);
    }

    // #2245 — selecting a date opens the day-panel listing that day's classes as feed rows (not a
    // type-group mini-menu); each row opens its EventDetail via OnItemSelected.
    [Fact]
    public async Task Month_DateWithItems_OpensDayPanelOfClassRows()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Wood class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        await todayCell.ClickAsync(new());

        Assert.Single(cut.FindAll(".fcal-panel"));
        Assert.Single(cut.FindAll(".fcal-shell--has-panel"));
        // #6495 / #10828 — the day-panel row is CalendarDayRow, which draws a timed class as the class row.
        Assert.Single(cut.FindAll(".fcal-panel .cdr-cr"));
    }

    // #8154 — the class row names its studio only on a day that MIXES studios. A one-class day is not mixed, whatever the eyebrow rule says (it needs 2+ rows to be constant, so a
    // lone row used to keep its studio); two studios on one day are.
    [Fact]
    public async Task Month_ClassRowDayPanel_NamesNoStudio_OnADayOfOneClass()
    {
        var cut = RenderMonth([MakeItem("Wood class", StudioToday, instructorName: "Марія Бондар", studioName: "Простір Дихання")]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.FindAll(".fcal-cell--today").First().ClickAsync(new());

        var row = Assert.Single(cut.FindAll(".fcal-panel .cr"));
        Assert.Contains("Марія Б.", row.TextContent);
        Assert.DoesNotContain("Простір Дихання", row.TextContent);
    }

    // A class with no studio (a teacher's own) is not a second studio: one own class and one studio class is a day of ONE studio.
    [Fact]
    public async Task Month_ClassRowDayPanel_AnOwnClassBesideOneStudioClass_IsNotAMixedDay()
    {
        var cut = RenderMonth(
        [
            MakeItem("Own class", StudioToday, instructorName: "Марія Бондар", studioName: ""),
            MakeItem("Studio class", StudioToday, instructorName: "Олена Коваль", studioName: "Простір Дихання"),
        ]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.FindAll(".fcal-cell--today").First().ClickAsync(new());

        var rows = cut.FindAll(".fcal-panel .cr");
        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain(rows, r => r.TextContent.Contains("Простір Дихання"));
    }

    [Fact]
    public async Task Month_ClassRowDayPanel_NamesTheStudio_OnADayThatMixesStudios()
    {
        var cut = RenderMonth(
        [
            MakeItem("Wood class", StudioToday, instructorName: "Марія Бондар", studioName: "Простір Дихання"),
            MakeItem("Fire class", StudioToday, instructorName: "Олена Коваль", studioName: "Студія Лотос"),
        ]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.FindAll(".fcal-cell--today").First().ClickAsync(new());

        var rows = cut.FindAll(".fcal-panel .cr");
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.TextContent.Contains("Простір Дихання"));
        Assert.Contains(rows, r => r.TextContent.Contains("Студія Лотос"));
    }

    // #6767 — an individual session's spine is a SHORT dash (the length is the type channel, §9: colour is never
    // the only signal) and its day-panel row says «Індивідуальне»; a group class beside it carries neither. The
    // group row is the control: without it "no label" would pass on a calendar that never learned the type.
    [Fact]
    public async Task Month_IndividualSession_GetsALabelledDayRow_GroupClassDoesNot()
    {
        const string IndividualWord = "Individual";
        var today = StudioToday;
        var individual = MakeItem("Практика 1:1", today) with { IndividualFlag = true };
        var group = MakeItem("Група", today);

        var cut = RenderMonth([individual, group]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count == 2);

        await cut.FindAll(".fcal-cell--today").First().ClickAsync(new());
        // #10828 layer 7c — a timed class is the class row; the type word follows the teacher (CalendarDayRow spec).
        var rows = cut.FindAll(".fcal-panel .cdr-cr");
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.TextContent.Contains("Практика 1:1") && r.TextContent.Contains(IndividualWord));
        Assert.Contains(rows, r => r.TextContent.Contains("Група") && !r.TextContent.Contains(IndividualWord));
    }

    // #2245 — selecting a class row raises OnItemSelected (the host opens EventDetail) and closes the
    // day-panel, so only one drill-in surface is open at a time.
    [Fact]
    public async Task Month_SelectingClassRow_FiresOnItemSelected_AndClosesPanel()
    {
        var today = StudioToday;
        TestCalItem? selected = null;

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Yoga", today)]))
            .Add(c => c.OnItemSelected,
                EventCallback.Factory.Create<TestCalItem>(this, i => selected = i)));

        // The default-today panel already lists today's class rows on load (#1779). CalendarDayRow has
        // no chevron (#6495) — the whole row is the click target, matching its role="button".
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count > 0);
        await cut.Find(".fcal-panel .cdr-cr button").ClickAsync(new());

        Assert.NotNull(selected);
        Assert.Equal("Yoga", selected!.Title);
        Assert.Empty(cut.FindAll(".fcal-panel"));
    }

    // #7226 — an empty day opens a panel with its header and no note and no class rows; the role assist
    // row below (covered separately) is the next step. The header is the control: the panel did open.
    [Fact]
    public async Task Month_EmptyDay_ShowsNoNote_NoClassRows()
    {
        var cut = RenderMonth([]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var cell = cut.FindAll(".fcal-cell").First(c => c.GetAttribute("role") == "button");
        await cell.ClickAsync(new());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fcal-panel .fcal-panel-date"));
            Assert.Empty(cut.FindAll(".fcal-panel p"));
            Assert.Empty(cut.FindAll(".fcal-panel .cdr-cr"));
        });
    }

    [Fact]
    public async Task Month_OnDateClick_FiredWhenDayOpened()
    {
        var today = StudioToday;
        DateOnly? received = null;

        var cut = RenderMonth([MakeItem("Fire class", today)],
            onDateClick: d => { received = d; return Task.CompletedTask; });

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        await todayCell.ClickAsync(new());

        Assert.NotNull(received);
        Assert.Equal(today, received.Value);
    }

    // #2245 — the day-panel lists every class of the day as its own row (no type-grouping), so each
    // class is individually selectable into its EventDetail.
    [Fact]
    public async Task Month_DayPanel_ListsEveryClassAsARow()
    {
        var today = StudioToday;
        var items = new[]
        {
            MakeItem("Wood A", today, "wood"),
            MakeItem("Wood B", today, "wood"),
            MakeItem("Fire C", today, "fire"),
        };

        var cut = RenderMonth(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        await todayCell.ClickAsync(new());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count >= 3);
        Assert.Equal(3, cut.FindAll(".fcal-panel .cdr-cr").Count);
    }

    // #6495 — with a named instructor, the instructor is the essence and Detail becomes "hall · class"
    // (owner-confirmed replacement for FlowCard's separate practice-name line).
    [Fact]
    public async Task Month_DayPanelRow_WithInstructor_TitleIsInstructor_DetailIsHallAndClass()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Hatha Yoga", today, instructorName: "Харитина Мамій", location: "Зал 1")]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count > 0);

        Assert.Equal("Hatha Yoga", cut.Find(".cr-n").TextContent);
        Assert.StartsWith("Харитина", cut.Find(".cr-w").TextContent);
        Assert.Equal("Зал 1", cut.Find(".cr-h").TextContent);
    }

    // With no named instructor, the class name takes the essence line (matching FlowCard's own rule) and
    // Detail is the hall alone — no separate practice line, since the essence already names the class.
    [Fact]
    public async Task Month_DayPanelRow_NoInstructor_TitleIsClassName_DetailIsHallAlone()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Morning Meditation", today, location: "Зал 1")]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count > 0);

        Assert.Equal("Morning Meditation", cut.Find(".cr-n").TextContent);
        Assert.Empty(cut.FindAll(".cr-w"));
        Assert.Equal("Зал 1", cut.Find(".cr-h").TextContent);
    }

    [Fact]
    public async Task Month_DayPanelRows_SameStudio_HideEyebrow()
    {
        var today = StudioToday;
        var cut = RenderMonth([
            MakeItem("Class A", today, studioName: "Sunrise Yoga"),
            MakeItem("Class B", today, studioName: "Sunrise Yoga"),
        ]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count >= 2);

        Assert.DoesNotContain("Sunrise Yoga", cut.Find(".fcal-panel").TextContent);
    }

    [Fact]
    public async Task Month_DayPanelRows_DifferentStudios_ShowEyebrow()
    {
        var today = StudioToday;
        var cut = RenderMonth([
            MakeItem("Class A", today, studioName: "Sunrise Yoga"),
            MakeItem("Class B", today, studioName: "Prana Pilates"),
        ]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count >= 2);

        var rows = cut.FindAll(".fcal-panel .cdr-cr");
        Assert.Contains(rows, r => r.TextContent.Contains("Sunrise Yoga"));
        Assert.Contains(rows, r => r.TextContent.Contains("Prana Pilates"));
    }

    [Fact]
    public async Task Month_DockSheetKey_ClosesPanel_AndThePanelCarriesNoCloseButton()
    {
        var cut = RenderMonth([MakeItem("Earth class", StudioToday)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());
        Assert.Single(cut.FindAll(".fcal-panel"));

        // component-canon §4d (#6831): no × on the panel and no dock key — a swipe-down is its exit.
        Assert.Empty(cut.FindAll(".fcal-panel-close"));
        Assert.DoesNotContain("×", cut.Find(".fcal-panel-hdr").TextContent);

        await cut.InvokeAsync(cut.Instance.SwipeClose);

        Assert.Empty(cut.FindAll(".fcal-panel"));
        Assert.Empty(cut.FindAll(".fcal-shell--has-panel"));
    }

    [Fact]
    public async Task Month_OnLoad_SelectsTodayWithDefaultPanel()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var selected = cut.FindAll(".fcal-cell--selected");
        Assert.Single(selected);
        Assert.Contains("fcal-cell--today", selected[0].ClassList);
        Assert.Single(cut.FindAll(".fcal-panel"));
        Assert.Single(cut.FindAll(".fcal-shell--panel-default"));
    }

    [Fact]
    public async Task Month_TappingDefaultToday_PromotesToUserPanel()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        Assert.Single(cut.FindAll(".fcal-shell--panel-default"));

        await cut.Find(".fcal-cell--today").ClickAsync(new());

        Assert.Empty(cut.FindAll(".fcal-shell--panel-default"));
        Assert.Single(cut.FindAll(".fcal-shell--has-panel"));
        Assert.Single(cut.FindAll(".fcal-panel"));
    }

    // ── Role-specific day-menu assist (§5) ──────────────────────────────────────

    // #3304 — a creator's day-menu offers ONE «Додати подію» row, pre-dated to the clicked day. It used
    // to offer three typed rows (#2732); the type moved inside the form, so the calendar now contributes
    // only the thing it uniquely knows — the DATE. #2732's rule that the calendar must not offer a
    // narrower create path than the feed still holds, and holds by itself: both open the same form.
    [Fact]
    public async Task Month_CreatorRole_DayMenu_ShowsOneCreateRow_NavigatesWithTheDate()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)], role: CalendarRole.Creator);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());

        var assistRows = cut.FindAll(".asr");
        Assert.Single(assistRows);

        await assistRows[0].ClickAsync(new());

        var uri = cut.Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains("/admin/schedule/new", uri);
        Assert.Contains($"date={today:yyyy-MM-dd}", uri);
        // The date is the calendar's contribution; the type is not its business any more.
        Assert.DoesNotContain("type=", uri);
    }

    [Fact]
    public async Task Month_ConsumerRole_DayMenu_ShowsFindAssist_NavigatesToDiscover()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)], role: CalendarRole.Consumer);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());

        var assist = cut.Find(".asr");
        Assert.Equal("Find a class", assist.QuerySelector(".asr-title")!.TextContent);

        await assist.ClickAsync(new());

        Assert.Contains("/practitioners", cut.Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #7162/component-canon §4b — an action row is titled by the act and carries no caption (#4799's mandatory
    // hint is retired: it clipped to one line and was not readable on a phone).
    [Theory]
    [InlineData(CalendarRole.Creator)]
    [InlineData(CalendarRole.Consumer)]
    public async Task Month_DayMenuAssistRow_CarriesNoCaption(CalendarRole role)
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)], role: role);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());

        Assert.NotEmpty(cut.FindAll(".asr"));
        Assert.Empty(cut.FindAll(".asr .asr-detail"));
    }

    // The assist row is the LAST menu item and appears even on an empty day (§5 · §6a — never a dead end).
    // #3304 — one create row, not the three typed ones this used to assert (#2732): the type moved inside
    // the form. What the test is really guarding is unchanged — an empty day is still not a dead end.
    [Fact]
    public async Task Month_EmptyDay_StillShowsRoleAssist()
    {
        var cut = RenderMonth([], role: CalendarRole.Creator);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        // #3234 — open TODAY (empty here), not the first grid cell (a leading PAST day): an empty day still
        // offers the creator's create row, but only for a day that is not in the past.
        await cut.Find(".fcal-cell--today").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".asr")));
        Assert.Equal("Add event", cut.Find(".asr .asr-title").TextContent);
    }

    // #3234 — a creator's PAST day offers NO create rows (and not the consumer «Знайти» either): a calendar
    // «Заняття/Серія/Майстер-клас» pre-dated to a past day would schedule a class that already happened.
    // Owner ruling 2026-07-22, calendar-affordance only — backdating stays reachable elsewhere (#2836).
    [Fact]
    public async Task Month_CreatorRole_PastDay_HidesCreateRows()
    {
        var cut = RenderMonth([], role: CalendarRole.Creator);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        // Page to the PREVIOUS month — every day belonging to THAT month is in the past — then open
        // one. Found live: waiting for zero .fcal-cell--today is wrong near a month boundary, because
        // the grid pads its trailing row with days FROM THE NEXT month (FlowCalendar.razor's
        // leading/trailing fill), and today's own cell keeps its --today class wherever it renders —
        // so if today falls in that trailing row (e.g. today = Aug 1, viewing July, whose 35-cell grid
        // trails into Aug 1-2), the count never reaches zero and this hangs until timeout. Wait for the
        // period label to actually change instead — the real signal that navigation completed — and
        // pick the past cell from `.fcal-cell--other` explicitly excluded, so a trailing NEXT-month day
        // (in the future, not the past) is never the one clicked.
        var initialPeriod = cut.Find(".fcal-period").TextContent;
        await cut.FindAll(".fcal-nav-btn").First().ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.Find(".fcal-period").TextContent != initialPeriod);

        var pastCell = cut.FindAll(".fcal-cell")
            .First(c => c.GetAttribute("role") == "button" && !c.ClassList.Contains("fcal-cell--other"));
        await pastCell.ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".asr")));
    }

    // #6832 — an assist row is offered only when its action is possible: none on a past day, for either
    // role (the consumer's «Знайти» used to leak there); today and a future day keep the role's row.
    [Theory]
    [InlineData(CalendarRole.Creator, -1, 0)]
    [InlineData(CalendarRole.Consumer, -1, 0)]
    [InlineData(CalendarRole.Creator, 1, 1)]
    [InlineData(CalendarRole.Consumer, 1, 1)]
    public async Task Month_AssistRows_AppearOnlyOnADayThatIsNotPast(CalendarRole role, int monthOffset, int expectedRows)
    {
        var cut = RenderMonth([], role: role);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var initialPeriod = cut.Find(".fcal-period").TextContent;
        var navButtons = cut.FindAll(".fcal-nav-btn");
        await (monthOffset < 0 ? navButtons.First() : navButtons.Last()).ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.Find(".fcal-period").TextContent != initialPeriod);

        var cell = cut.FindAll(".fcal-cell")
            .First(c => c.GetAttribute("role") == "button" && !c.ClassList.Contains("fcal-cell--other"));
        await cell.ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Equal(expectedRows, cut.FindAll(".asr").Count));
    }

    [Fact]
    public async Task Month_ConsumerRole_Today_OffersFindAssist()
    {
        var cut = RenderMonth([], role: CalendarRole.Consumer);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Equal("Find a class", cut.Find(".asr .asr-title").TextContent));
    }

    // ── Header period label (§5) ────────────────────────────────────────────────

    // #4860 — this test ASSERTED THE DEFECT. It read `DateTime.UtcNow` and required the period label to
    // match the UTC month, which is exactly what the component wrongly did, so it stayed green for as
    // long as the bug existed and would have turned red on the fix. The label shows the STUDIO's month;
    // the two differ for the three hours between UTC and Kyiv midnight, and on the 1st of a month that
    // is a different month name. Anchored on StudioToday, it now fails if the anchor regresses to UTC
    // during that window instead of agreeing with it.
    [Fact]
    public async Task Header_PeriodLine_ShowsMonthNameAndYear()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-period").Count > 0);

        var text = cut.Find(".fcal-period").TextContent;
        // Month name (not just the year) + the year — e.g. "July 2026".
        Assert.Contains(today.ToDateTime(TimeOnly.MinValue).ToString("MMMM"), text);
        Assert.Contains(today.Year.ToString(), text);
    }

    // ── Week feed-barrel ───────────────────────────────────────────────────────

    [Fact]
    public async Task Week_RendersByDayRows_NotAGridOfSlots()
    {
        var today = StudioToday;
        var cut = RenderWeek([MakeItem("Yoga", today), MakeItem("Pilates", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        // The week below 768 lists the classes as the one-line by-day rows of the board, not as a 7-column slot grid.
        Assert.NotEmpty(cut.FindAll(".fcal-week"));
        Assert.Empty(cut.FindAll(".fcal-grid"));
        Assert.Equal(2, cut.FindAll(".fcal-week-item .cr").Count);
        Assert.NotEmpty(cut.FindAll(".fcal-week-day"));
    }

    // #3316 — the fallback CSS (@supports not (animation-timeline: view()), prefers-reduced-motion) has
    // no scroll position to derive the focus row from, so the row nearest «зараз» must be marked in
    // markup — exactly as FeedPage marks data-fd-now (component-canon §6: focus is a law of the row
    // list, not a decoration the animation alone may carry).
    [Fact]
    public async Task Week_MarksTheItemNearestNow_ForTheAnimationFallback()
    {
        // #3546: anchored to STUDIO noon today, not to UtcNow ± hours. The old fixture put "Past" two
        // hours before now, which for the three hours after midnight in Kyiv is the previous studio day —
        // outside the week the component windows, so only two of the three rows ever rendered and the
        // wait timed out. The marked row is derived here rather than hardcoded, so the assertion states
        // the rule (nearest to now wins) instead of a name that depends on the clock.
        var now = DateTimeOffset.UtcNow;
        var noon = StudioNoonUtc();
        var past = new TestCalItem(Guid.NewGuid(), "Past", noon.AddHours(-2), noon.AddHours(-1), "Studio", "wood", 0, null, null, FeedItemKind.Schedule);
        var future = new TestCalItem(Guid.NewGuid(), "Future", noon.AddHours(3), noon.AddHours(4), "Studio", "wood", 0, null, null, FeedItemKind.Schedule);
        var nearest = new TestCalItem(Guid.NewGuid(), "Nearest", noon.AddMinutes(10), noon.AddMinutes(70), "Studio", "wood", 0, null, null, FeedItemKind.Schedule);
        var expected = new[] { past, future, nearest }
            .MinBy(i => Math.Abs((i.StartUtc - now).Ticks))!.Title;

        var cut = RenderWeek([past, future, nearest]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item").Count == 3);

        var marked = cut.FindAll(".fcal-week-item[data-fcal-week-now]");
        Assert.Single(marked);
        Assert.Contains(expected, marked[0].TextContent);
    }

    // #7226 — no fallback text: an empty week with no host message renders the barrel and no note.
    [Fact]
    public async Task Week_WhenEmpty_WithoutMessage_RendersBarrelAndNoNote()
    {
        var cut = RenderWeek([]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        Assert.NotEmpty(cut.FindAll(".fcal-week"));
        Assert.Empty(cut.FindAll(".fcal-empty-note"));
    }

    // #7280 — an empty week still shows its seven days (name + date), as a filled week does.
    [Fact]
    public async Task Week_WhenEmpty_ShowsTheSevenDayHeaders()
    {
        var cut = RenderWeek([]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        Assert.Equal(7, cut.FindAll(".fcal-week-byday-hdr").Count);
        Assert.Empty(cut.FindAll(".fcal-week-item"));
    }

    // The control: a filled week keeps hiding its quiet days.
    [Fact]
    public async Task Week_WhenFilled_StillHidesDaysWithoutEvents()
    {
        var cut = RenderWeek([MakeItem("Yoga", StudioToday)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item").Count > 0);

        Assert.Single(cut.FindAll(".fcal-week-byday-hdr"));
    }

    // The control: a host that passes a message (SchedulePage) still gets it.
    [Fact]
    public async Task Week_WhenEmpty_WithMessage_RendersThatNote()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.EmptyMessage, "Nothing scheduled.")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        Assert.Equal("Nothing scheduled.", Assert.Single(cut.FindAll(".fcal-empty-note")).TextContent);
    }

    [Fact]
    public async Task Week_ItemSelected_FiresOnItemSelected()
    {
        var today = StudioToday;
        TestCalItem? selected = null;

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Yoga", today)]))
            .Add(c => c.OnItemSelected,
                EventCallback.Factory.Create<TestCalItem>(this, i => selected = i)));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item .cr").Count > 0);

        await cut.Find(".fcal-week-item .cr").ClickAsync(new());

        Assert.NotNull(selected);
        Assert.Equal("Yoga", selected!.Title);
    }

    [Fact]
    public async Task Week_OpeningAnItem_AlsoSelectsItsDayInTheStrip()
    {
        // A day that is not the default pick (today), so the assertion can fail: Monday, or Tuesday when today is Monday.
        var monday = WeekMonday();
        var day = StudioToday == monday ? monday.AddDays(1) : monday;
        var cut = RenderWeek([MakeItem("Yoga", day)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item .cr").Count > 0);
        await cut.Find(".fcal-week-item .cr").ClickAsync(new());

        cut.WaitForAssertion(() =>
        {
            var sel = cut.FindAll(".fcal-wstrip-day--sel");
            Assert.Single(sel);
            Assert.Equal(day.ToString("d MMMM"), sel[0].GetAttribute("aria-label"));
        });
    }

    [Fact]
    public async Task Week_PagingToAnotherWeek_ResetsSelection()
    {
        var today = StudioToday;
        var cut = RenderWeek([MakeItem("Yoga", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-wstrip-day").Count == 7);
        await cut.FindAll(".fcal-wstrip-day")[6].ClickAsync(new());
        cut.WaitForAssertion(() => Assert.Contains("fcal-wstrip-day--sel", cut.FindAll(".fcal-wstrip-day")[6].ClassList));

        await cut.FindAll(".fcal-nav-btn").Last().ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        // Paging clears the previous week's stale selection: the strip picks the new week's first day.
        cut.WaitForAssertion(() =>
        {
            var sel = cut.FindAll(".fcal-wstrip-day").Select((d, i) => (d, i)).Where(x => x.d.ClassList.Contains("fcal-wstrip-day--sel")).ToList();
            Assert.Single(sel);
            Assert.Equal(0, sel[0].i);
        });
    }

    // ── Header toggle ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Header_Toggle_SwitchesFromMonthToWeek()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);
        Assert.NotEmpty(cut.FindAll(".fcal-grid"));
        Assert.Empty(cut.FindAll(".fcal-week"));

        // The centred segmented control's first item is Тиждень (Week) → switches the representation.
        await cut.FindAll(".seg-item").First().ClickAsync(new());

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);
        Assert.NotEmpty(cut.FindAll(".fcal-week"));
        Assert.Empty(cut.FindAll(".fcal-grid"));
    }

    // ── LoadItems as a changing parameter (#3309) ──────────────────────────────

    // The window follows the CURRENT LoadItems, not the one the component happened to be constructed
    // with. A host page builds this delegate from state that can resolve after the first render (the
    // active facet, #2583) — loading only in OnInitializedAsync left the calendar showing the pre-
    // resolution scope forever, until an unrelated action (paging a month) called the loader again.
    [Fact]
    public async Task LoadItems_WhenReplaced_ReloadsTheWindowFromTheNewLoader()
    {
        var today = StudioToday;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, EmptyLoader));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);
        Assert.Empty(cut.FindAll(".fcal-ev"));

        var items = new[] { MakeItem("Class", today) };
        cut.Render(p => p.Add(c => c.LoadItems,
            (Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<TestCalItem>>>)((_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>(items))));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count > 0);
    }

    // The control for the test above — without it, "reloads when the parameter changes" is satisfied just
    // as well by reloading on EVERY render, which costs a full window query per render of the host page.
    [Fact]
    public async Task LoadItems_Unchanged_DoesNotReloadOnReRender()
    {
        var calls = 0;
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<TestCalItem>>> loader = (_, _) =>
        {
            calls++;
            return Task.FromResult<IReadOnlyList<TestCalItem>>([]);
        };

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, loader));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-grid").Count > 0);
        Assert.Equal(1, calls);

        cut.Render(p => p.Add(c => c.LoadItems, loader));
        cut.Render();

        Assert.Equal(1, calls);
    }

    private static Task<IReadOnlyList<TestCalItem>> EmptyLoader(DateTimeOffset from, DateTimeOffset to)
        => Task.FromResult<IReadOnlyList<TestCalItem>>([]);

    // ── Helpers ─────────────────────────────────────────────────────────────────

    // #6551 — a viewer with no tenant is handed the venue-less form by the page; the calendar just follows
    // the href it is given and still contributes the date.
    [Fact]
    public async Task Month_CreatorRole_CreateHref_OverridesTheDestination_KeepingTheDate()
    {
        var today = StudioToday;
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.CreateHref, "/practitioner/events/new")
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Class", today)])));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());
        await cut.Find(".asr").ClickAsync(new());

        var uri = cut.Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains("/practitioner/events/new", uri);
        Assert.DoesNotContain("/admin/schedule/new", uri);
        Assert.Contains($"date={today:yyyy-MM-dd}", uri);
    }

    // ── Event sources (#6962) ───────────────────────────────────────────────────

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderSources(TestCalItem[] items, bool allow = true) =>
        ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.ShowSources, allow)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items))));

    private static TestCalItem Sourced(string title, CalendarEventSource source) =>
        MakeItem(title, StudioToday) with { SourceValue = source };

    // Owner 2026-10-22 (12:17), #8304: the old «Фільтр подій» block under the grid is gone — no board draws it, and its role passes to «Роль · Стежу» (22m, not built yet, no temporary replacement).
    // For every role, in the month and in the week: no fieldset, no tag, no title — while the things that stay are there (the FlowFilter row, the calendar itself, the source mark on a row).
    [Theory]
    [InlineData(CalendarRole.Consumer, CalendarMode.Month)]
    [InlineData(CalendarRole.Consumer, CalendarMode.Week)]
    [InlineData(CalendarRole.Creator, CalendarMode.Month)]
    [InlineData(CalendarRole.Creator, CalendarMode.Week)]
    public async Task NoEventFilterBlock_IsDrawnUnderTheCalendar_ForAnyRole(CalendarRole role, CalendarMode mode)
    {
        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, mode)
            .Add(c => c.Role, role)
            .Add(c => c.ShowSources, role == CalendarRole.Consumer)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([
                Sourced("own", CalendarEventSource.Own),
                Sourced("teacher", CalendarEventSource.FollowedTeacher),
                MakeItem("closed", StudioToday) with { ClosedCount = 3 }]))));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-filter-row").Count > 0);

        Assert.NotEmpty(cut.FindAll(".fcal-grid, .fcal-wgrid, .fcal-bydays"));   // the positive half: the calendar is drawn and the filter row is there
        Assert.Empty(cut.FindAll("fieldset.fcal-filter, .fcal-filter-title, .fcal-filter-list, .fcal-chip"));
        Assert.DoesNotContain("Event filter", cut.Markup);
    }

    // ── Day marks and legend placement (#7180) ──────────────────────────────────

    [Fact]
    public async Task Weekend_SaturdayAndSunday_MarkOnlyTheColumnNames()
    {
        var cut = RenderSources([Sourced("own", CalendarEventSource.Own)], allow: false);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        Assert.Empty(cut.FindAll(".fcal-cell--weekend"));
        var headers = cut.FindAll(".fcal-day-hdr");
        Assert.Equal([5, 6], headers.Select((h, i) => (h, i)).Where(x => x.h.ClassList.Contains("fcal-day-hdr--weekend")).Select(x => x.i).ToArray());
    }

    // #8459 — the filter row's choices are a device setting: saved when they change, restored on the next mount.
    [Fact]
    public async Task Filter_IsSavedOnChange_AndRestoredOnTheNextMount()
    {
        var today = StudioToday;
        TestCalItem[] items =
        [
            Class("Teach", today, "hatha") with { RoleValue = CalendarEventRole.Teaching },
            Class("Go", today, "hatha") with { RoleValue = CalendarEventRole.Attending },
        ];
        var prefs = JSInterop.SetupModule($"./js/calendar-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        prefs.Setup<string?>("getFilter").SetResult("""{"sources":["mine"]}""");
        var setFilter = prefs.SetupVoid("setFilter", _ => true);
        setFilter.SetVoidResult();

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items))
            .Add(c => c.LoadFollowed, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([FollowedClass("Yin", today)])));
        await cut.WaitForStateAsync(() => LinesOnToday(cut) == 2);

        await cut.InvokeAsync(() => cut.FindComponent<FlowFilter>().Instance.OnChange.InvokeAsync(new FilterChange("source", ["teachers"])));

        Assert.Equal(1, LinesOnToday(cut));
        Assert.Contains("teachers", (string)setFilter.Invocations.Last().Arguments[0]!);
    }

    // A value an older version wrote («Роль»: teaching, following…) names nothing now: it is dropped and the filter reads as its default, all three sources on.
    [Fact]
    public async Task AFilterStoredByTheOldRoleVersion_IsIgnored_AndAllSourcesAreOn()
    {
        var today = StudioToday;
        var prefs = JSInterop.SetupModule($"./js/calendar-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        prefs.Setup<string?>("getFilter").SetResult("""{"roles":["teaching","following"]}""");
        prefs.SetupVoid("setFilter", _ => true).SetVoidResult();

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([Class("Teach", today, "hatha") with { RoleValue = CalendarEventRole.Teaching }]))
            .Add(c => c.LoadFollowed, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([FollowedClass("Yin", today)])));

        await cut.WaitForStateAsync(() => LinesOnToday(cut) == 2);
        Assert.Empty(cut.FindAll(".ff-reset"));
    }

    [Fact]
    public async Task StatusFilter_DefaultsToUpcoming_AndPastShowsOnceChosen_ResetBringsTheDefaultBack()
    {
        UseWallClock();
        var ended = Sourced("ended", CalendarEventSource.Own) with { EndUtc = DateTimeOffset.UtcNow.AddMinutes(-1) };
        var upcoming = Sourced("upcoming", CalendarEventSource.Own) with { EndUtc = DateTimeOffset.UtcNow.AddDays(2) };
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([ended, upcoming])));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill").Count > 0);

        // D52-X83 — the default shows everything of today, so a class that ended a minute ago is still there.
        Assert.Equal(2, cut.FindAll(".fcal-cell--today .fcal-ev").Count);
        Assert.Contains("Upcoming", cut.Find(".ff-row .ff-pill[data-category='status']").TextContent);

        await cut.InvokeAsync(() => cut.FindComponent<FlowFilter>().Instance.OnChange.InvokeAsync(new FilterChange("status", ["upcoming"])));
        Assert.Single(cut.FindAll(".fcal-cell--today .fcal-ev"));

        await cut.InvokeAsync(() => cut.FindComponent<FlowFilter>().Instance.OnReset.InvokeAsync());
        Assert.Equal(2, cut.FindAll(".fcal-cell--today .fcal-ev").Count);
    }

    // «Майбутні» — a class that has not ended; one that ended today is also shown by default (D52-X83) and is «Завершені» once the status is chosen. The one exception is the OLD phone screen (below 768 px, Release.Calendar.PhoneBoards
    // off), where no filter is drawn to bring the ended classes back; it goes with the flag.
    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderWithAnEndedClassAsync(bool narrow)
    {
        UseWallClock();
        // Two roles, so the dots of the phone month tell the two classes apart.
        var ended = Sourced("ended", CalendarEventSource.Own) with { EndUtc = DateTimeOffset.UtcNow.AddMinutes(-1), RoleValue = CalendarEventRole.Teaching };
        var upcoming = Sourced("upcoming", CalendarEventSource.Own) with { EndUtc = DateTimeOffset.UtcNow.AddDays(2), RoleValue = CalendarEventRole.Attending };
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([ended, upcoming])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count > 0 || cut.FindAll(".fcal-cell--today .fcal-dot").Count > 0);
        await cut.InvokeAsync(() => cut.Instance.PhoneWidth(narrow));
        return cut;
    }

    // #10655: the desk boards name the source filter «Роль», the phone boards «Джерело»; «Статус» stands right after it.
    [Theory]
    [InlineData(false, "Role")]
    [InlineData(true, "Source")]
    public async Task SourceFilter_IsNamedByWidth_AndStatusFollowsIt(bool narrow, string key)
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([]))
            .Add(c => c.LoadFollowed, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([])));
        await cut.WaitForStateAsync(() => cut.FindAll(".ff-pill[data-category='source']").Count > 0);
        await cut.InvokeAsync(() => cut.Instance.PhoneWidth(narrow));

        Assert.Contains(key, cut.Find(".ff-pill[data-category='source']").TextContent);
        var ids = cut.FindAll(".ff-pill[data-category]").Select(e => e.GetAttribute("data-category")).ToList();
        Assert.Equal(ids.IndexOf("source") + 1, ids.IndexOf("status"));
    }

    [Fact]
    public async Task StatusFilter_OnThePhoneWithTheFlagOn_IsApplied()
    {
        var cut = await RenderWithAnEndedClassAsync(narrow: true);

        Assert.NotEmpty(cut.FindAll(".ff-pill[data-category='status']"));
        Assert.Equal(2, cut.FindAll(".fcal-cell--today .fcal-dot").Count);
    }

    // #7193 — each role sees its own projection: a Creator (teacher/host) calendar never shows followed events.
    [Fact]
    public async Task Creator_NeverShowsFollowedEvents_EvenWhenTheLoaderHandsThemOver()
    {
        TestCalItem[] items = [
            Sourced("own", CalendarEventSource.Own),
            Sourced("teacher", CalendarEventSource.FollowedTeacher),
            Sourced("studio", CalendarEventSource.FollowedStudio)];
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, CalendarRole.Creator)
            .Add(c => c.ShowSources, true)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>(items)));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count > 0);

        Assert.Single(cut.FindAll(".fcal-cell--today .fcal-ev"));
    }

    [Fact]
    public async Task Consumer_StillShowsFollowedEvents_SoOnlyTheCreatorProjectionNarrows()
    {
        var cut = RenderSources([
            Sourced("own", CalendarEventSource.Own),
            Sourced("teacher", CalendarEventSource.FollowedTeacher)]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count == 2);
    }

    // #7226, 22m — a followed row carries the dashed chip «в обраному» at the top of its right column (above the time), for a followed teacher and a followed space alike; an own row
    // carries none. The own row's time is the control: the side column rendered, the chip is absent from it.
    [Fact]
    public async Task Sources_DayPanelRows_NameTheirSourceInAChip_OwnRowsCarryNone()
    {
        var cut = RenderSources([
            Sourced("own", CalendarEventSource.Own),
            Sourced("teacher", CalendarEventSource.FollowedTeacher),
            Sourced("studio", CalendarEventSource.FollowedStudio)]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);
        cut.Find(".fcal-cell--today").Click();

        var rows = cut.FindAll(".fcal-panel .cdr-cr");
        Assert.Equal(3, rows.Count);
        var chips = rows.Select(r => r.QuerySelector(".csm")).OfType<AngleSharp.Dom.IElement>().ToList();
        Assert.Equal(2, chips.Count);
        Assert.All(chips, c => Assert.Contains("favorites", c.TextContent));
        // #11449 — the three rows share one start, so their order is the id's, not the order the source listed them in: the own row is found, not assumed first.
        var own = Assert.Single(rows, s => s.QuerySelectorAll(".csm").Length == 0);
        Assert.Empty(own.QuerySelectorAll(".cr-sc"));
        Assert.All(rows.Where(s => !ReferenceEquals(s, own)), s => Assert.True(s.QuerySelector(".cr-sc")!.FirstElementChild!.ClassList.Contains("csm")));
        Assert.Empty(cut.FindAll(".csm-shape"));
    }

    // #7226 — the Week list's rows carry the source chip; an own row carries none (the control: its row is drawn, the chip is absent).
    [Fact]
    public async Task Sources_WeekRows_CarryTheChip_OwnRowsCarryNone()
    {
        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.ShowSources, true)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([
                Sourced("own", CalendarEventSource.Own),
                Sourced("teacher", CalendarEventSource.FollowedTeacher),
                Sourced("studio", CalendarEventSource.FollowedStudio)])));
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-item").Count == 3);

        Assert.Equal(["favorites", "favorites"], cut.FindAll(".fcal-week-item .csm").Select(c => c.TextContent).ToList());

        // The own row is the control: its row is drawn and carries no chip.
        var rows = cut.FindAll(".fcal-week-item .cr");
        Assert.Equal(3, rows.Count);
        Assert.Single(rows, r => r.QuerySelector(".csm") is null);
    }

    [Fact]
    public async Task Sources_WithoutOptIn_DayPanelRowsCarryNoMarker()
    {
        var cut = RenderSources([Sourced("teacher", CalendarEventSource.FollowedTeacher)], allow: false);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);
        cut.Find(".fcal-cell--today").Click();

        Assert.NotEmpty(cut.FindAll(".cdr-cr"));
        Assert.Empty(cut.FindAll(".csm"));
    }

    // The month with its desk rows drawn (the cell's rows are what a day shows now).
    private async Task<IRenderedComponent<FlowCalendar<TestCalItem>>> RenderDeskMonth(params TestCalItem[] items)
    {
        var prefs = JSInterop.SetupModule($"./js/calendar-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        prefs.Setup<string?>("getFilter").SetResult(null);
        var cut = RenderMonth(items);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today .fcal-ev").Count > 0);
        return cut;
    }

    [Fact]
    public async Task Month_HasNoExpandHandle()
    {
        var cut = await RenderDeskMonth(MakeItem("Hatha", StudioToday));

        Assert.Empty(cut.FindAll(".fcal-handle"));
        Assert.Empty(cut.FindAll(".fcal-shell--expanded"));
    }

    [Fact]
    public async Task DayPanel_HasNoDaySubLabel_AndNamesOnlyTheDate()
    {
        var cut = await RenderDeskMonth(MakeItem("Hatha", StudioToday));

        cut.Find(".fcal-cell--today").Click();

        Assert.Empty(cut.FindAll(".fcal-panel-hdr-sub"));
        Assert.DoesNotContain("Заняття дня", cut.Find(".fcal-panel-hdr").TextContent);
        Assert.NotEmpty(cut.Find(".fcal-panel-date").TextContent);
    }

    [Fact]
    public async Task DayPanel_GripRaisesAndLowersTheSheet()
    {
        var cut = await RenderDeskMonth(MakeItem("Hatha", StudioToday));
        cut.Find(".fcal-cell--today").Click();
        var grip = cut.Find(".fcal-panel-grip");
        Assert.Equal("false", grip.GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".fcal-panel--raised"));

        grip.Click();
        Assert.Single(cut.FindAll(".fcal-panel--raised"));
        Assert.Equal("true", cut.Find(".fcal-panel-grip").GetAttribute("aria-expanded"));

        cut.Find(".fcal-panel-grip").Click();
        Assert.Empty(cut.FindAll(".fcal-panel--raised"));
    }

    [Fact]
    public async Task DayPanel_RaisedSheet_ComesDownBeforeItCloses()
    {
        var cut = await RenderDeskMonth(MakeItem("Hatha", StudioToday));
        cut.Find(".fcal-cell--today").Click();
        await cut.InvokeAsync(() => cut.Instance.SwipeRaise());
        Assert.Single(cut.FindAll(".fcal-panel--raised"));

        await cut.InvokeAsync(() => cut.Instance.SwipeClose());
        Assert.Empty(cut.FindAll(".fcal-panel--raised"));
        Assert.NotEmpty(cut.FindAll(".fcal-panel"));

        await cut.InvokeAsync(() => cut.Instance.SwipeClose());
        Assert.Empty(cut.FindAll(".fcal-panel"));
    }

    // #8849 / D52-C8 (board CalendarMonthCreated) — after creating a class the calendar opens on that class's date, not on today, and the new class is the highlighted one.
    [Fact]
    public async Task Month_StartDateOpensItsPanel_AndHighlightsOnlyTheCreatedClass()
    {
        var today = StudioToday;
        var startDate = new DateOnly(today.Year, today.Month, today.Day == 15 ? 16 : 15);
        var created = MakeItem("Created class", startDate);
        var other = MakeItem("Other class", startDate);

        var cut = ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.StartDate, startDate)
            .Add(c => c.HighlightId, created.Id)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([created, other]))));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count == 2);

        var highlighted = cut.FindAll(".fcal-panel .fcal-created");
        Assert.Single(highlighted);
        Assert.Contains("Created class", highlighted[0].TextContent);
        Assert.DoesNotContain("Other class", highlighted[0].TextContent);

        // On a phone the day list is opened, not left behind the default focus that waits for a tap.
        Assert.Empty(cut.FindAll(".fcal-shell--panel-default"));

        // The month cell marks the same class, and only it.
        var cellChips = cut.FindAll(".fcal-ev--created");
        Assert.Single(cellChips);
        Assert.Contains("Created class", cellChips[0].TextContent);
    }

    [Fact]
    public async Task Month_WithoutHighlightId_HighlightsNothing()
    {
        var today = StudioToday;
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-panel .cdr-cr").Count == 1);

        Assert.Empty(cut.FindAll(".fcal-created"));
    }

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderMonth(
        TestCalItem[] items,
        Func<DateOnly, Task>? onDateClick = null,
        CalendarRole role = CalendarRole.Consumer)
    {
        return Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, role)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>(items))
            .Add(c => c.OnDateClick,
                onDateClick is not null
                    ? EventCallback.Factory.Create<DateOnly>(this, onDateClick)
                    : EventCallback<DateOnly>.Empty));
    }

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderWeek(TestCalItem[] items)
    {
        return ShowEveryStatus(Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>(items))));
    }

    // «Статус» defaults to «Майбутні» (DeskCalStatus), and these fixtures are anchored on this week's days, some of them already past: a test that is not about the status
    // opens the filter's every choice first, so what it asserts does not depend on the day it runs.
    private static IRenderedComponent<FlowCalendar<TestCalItem>> ShowEveryStatus(IRenderedComponent<FlowCalendar<TestCalItem>> cut)
    {
        cut.WaitForState(() => cut.FindAll(".ff-pill").Count > 0);
        var filter = cut.FindComponent<FlowFilter>();
        cut.InvokeAsync(() => filter.Instance.OnChange.InvokeAsync(new FilterChange("status", ["upcoming", "past", "cancelled"]))).GetAwaiter().GetResult();
        return cut;
    }

    // ── #4860 — the month anchor must be STUDIO time, pinned so it can fail on any day ──────────

    // Kyiv is UTC+3 in summer, so between 21:00Z and midnight Kyiv the UTC date is still YESTERDAY —
    // and on the last day of a month, yesterday is a different MONTH. That was the whole defect:
    // OnInitialized anchored the grid on DateTime.UtcNow while the 'today' cell and the day-panel used
    // StudioTime, so for three hours the calendar rendered August with a September today-cell in it.
    //
    // These tests pin the clock rather than waiting for a month boundary. That is the point: the
    // previous suite could only have caught this during a three-hour window once a month, which is why
    // a green run on 31 August and a red run on 1 September had no code between them.
    private const string BoundaryInstantUtc = "2026-08-31T21:30:00Z";   // = 2026-09-01 00:30 Kyiv

    private void PinClock(string utcInstant) =>
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
            new FixedClock(DateTimeOffset.Parse(utcInstant, System.Globalization.CultureInfo.InvariantCulture))));

    [Fact]
    public async Task Month_AtTheUtcMonthBoundary_AnchorsOnTheStudioMonthNotUtc()
    {
        PinClock(BoundaryInstantUtc);
        var studioToday = new DateOnly(2026, 9, 1);

        var cut = RenderMonth([MakeItem("Class", studioToday)]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        // The period label is the grid's own account of which month it is showing. Before the fix this
        // read "August 2026" while the studio was already in September.
        Assert.Contains("2026", cut.Find(".fcal-period").TextContent);
        Assert.Equal(
            new DateTime(2026, 9, 1).ToString("MMMM", System.Globalization.CultureInfo.CurrentCulture),
            cut.Find(".fcal-period").TextContent.Trim().Split(' ')[0],
            ignoreCase: true);
    }

    [Fact]
    public async Task Month_AtTheUtcMonthBoundary_StillSelectsTodayAndOpensTheDefaultPanel()
    {
        PinClock(BoundaryInstantUtc);

        var cut = RenderMonth([MakeItem("Class", new DateOnly(2026, 9, 1))]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        // Before the fix today's cell existed but was a TRAILING day of the August grid, so it was not
        // IsCurrentMonth, SelectTodayByDefault matched nothing, and both of these were empty while
        // .fcal-cell--today was present — a state that reads as "the calendar is broken", not as
        // "the month is wrong".
        var selected = cut.FindAll(".fcal-cell--selected");
        Assert.Single(selected);
        Assert.Contains("fcal-cell--today", selected[0].ClassList);
        Assert.Single(cut.FindAll(".fcal-panel"));
        Assert.Single(cut.FindAll(".fcal-shell--panel-default"));
    }

    // The control: away from a month boundary the two clocks agree, so the same assertions must hold
    // for a reason that is NOT the fix. Without this, both tests above would also pass against a
    // component that simply always rendered September.
    [Fact]
    public async Task Month_AwayFromAnyBoundary_SelectsTodayTheSameWay()
    {
        PinClock("2026-09-15T12:00:00Z");

        var cut = RenderMonth([MakeItem("Class", new DateOnly(2026, 9, 15))]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var selected = cut.FindAll(".fcal-cell--selected");
        Assert.Single(selected);
        Assert.Contains("fcal-cell--today", selected[0].ClassList);
    }

    // #3546 — noon of the STUDIO's today, expressed in UTC. Fixtures anchored here stay inside the day
    // (and therefore inside the week) whatever the wall clock says when the suite runs.
    private static DateTimeOffset StudioNoonUtc() =>
        new DateTimeOffset(StudioToday.Year, StudioToday.Month, StudioToday.Day, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Month_WhenLoaderIsSwappedMidLoad_TheSlowSupersededLoadNeverOverwritesTheNewerOne()
    {
        var today = StudioToday;
        var slowStarted = new TaskCompletionSource();
        var releaseSlow = new TaskCompletionSource();
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<TestCalItem>>> consumer = async (_, _) =>
        {
            slowStarted.TrySetResult();
            await releaseSlow.Task;
            return [MakeItem("Consumer", today)];
        };
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<TestCalItem>>> creator =
            (_, _) => Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Creator", today)]);

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, consumer));
        await slowStarted.Task;

        cut.Render(p => p.Add(c => c.LoadItems, creator));
        releaseSlow.SetResult();

        await cut.WaitForStateAsync(() => cut.Markup.Contains("Creator"));
        Assert.DoesNotContain("Consumer", cut.Markup);
    }

    private static TestCalItem MakeItem(
        string title, DateOnly date, string? element = "wood",
        FeedItemKind kind = FeedItemKind.Schedule,
        string? instructorName = null, string? location = null, string studioName = "Studio")
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 10, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), title, start, start.AddHours(1), studioName, element, 0, null, null, kind,
            instructorName, location);
    }

    private sealed record TestCalItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId, FeedItemKind Kind,
        string? InstructorNameValue = null, string? LocationValue = null,
        bool IndividualFlag = false,
        CalendarEventSource SourceValue = CalendarEventSource.Own,
        int? ClosedCount = null,
        string? DisciplineKeyValue = null,
        CalendarEventRole? RoleValue = null,
        FlowOS.BuildingBlocks.Domain.Online.ClassFormat FormatValue = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson) : IEventFeedItem
    {
        FlowOS.BuildingBlocks.Domain.Online.ClassFormat IEventFeedItem.ClassFormat => FormatValue;
        string? IEventFeedItem.DisciplineKey => DisciplineKeyValue;
        CalendarEventRole? IEventFeedItem.CalendarRole => RoleValue;
        bool IEventFeedItem.IsIndividual => IndividualFlag;
        CalendarEventSource IEventFeedItem.CalendarSource => SourceValue;
        int? IEventFeedItem.RunAttendedCount => ClosedCount;
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IEventFeedItem.InstructorName => InstructorNameValue;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.Location => LocationValue;
    }
}
