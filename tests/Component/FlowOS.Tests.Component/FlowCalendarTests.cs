using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowCalendar — the consolidated calendar (supersedes FlowMonthGrid + FlowCalendarGrid).
// Covers Month grid (day headers, event-lines ≤5 + +N, drill-in mini-menu, #1779 default-today),
// the Week feed-barrel (FlowFeedItem rows, item selection), and the header Тиждень/Місяць toggle.
public sealed class FlowCalendarTests : FlowOSTestContext
{
    // ── Month grid ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Month_ShowsSevenDayHeadersAndCellRange()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-day-hdr").Count == 7);

        Assert.Equal(7, cut.FindAll(".fcal-day-hdr").Count);
        var cells = cut.FindAll(".fcal-cell").Count;
        Assert.True(cells is >= 28 and <= 42, $"Expected 28–42 cells, got {cells}");
    }

    [Fact]
    public async Task Month_WhenEmpty_StillRendersGridWithQuietNote()
    {
        var cut = RenderMonth([]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-day-hdr").Count == 7);

        Assert.Equal(7, cut.FindAll(".fcal-day-hdr").Count);
        Assert.True(cut.FindAll(".fcal-cell").Count >= 28);
        Assert.Single(cut.FindAll(".fcal-empty-note"));
        Assert.Empty(cut.FindAll(".fcal-empty"));
    }

    [Fact]
    public async Task Month_EventLines_OnePerEvent_UpToFive()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var items = Enumerable.Range(0, 3).Select(i => MakeItem($"Class {i}", today)).ToArray();

        var cut = RenderMonth(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        // Three events → three stacked lines, no overflow chip.
        Assert.Equal(3, todayCell.QuerySelectorAll(".fcal-line").Length);
        Assert.Empty(todayCell.QuerySelectorAll(".fcal-more"));
    }

    [Fact]
    public async Task Month_EventLines_CapAtFive_WithPlusNRemainder()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var items = Enumerable.Range(0, 8).Select(i => MakeItem($"Class {i}", today)).ToArray();

        var cut = RenderMonth(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        // Eight events → five lines rendered (desktop cap); CSS hides lines 4-5 on mobile (#2014).
        Assert.Equal(5, todayCell.QuerySelectorAll(".fcal-line").Length);
        // Two remainder chips pre-rendered, one per device tier — CSS shows only the matching one.
        Assert.Equal("5 more", todayCell.QuerySelector(".fcal-more--mobile")!.TextContent);
        Assert.Equal("3 more", todayCell.QuerySelector(".fcal-more--desktop")!.TextContent);
    }

    [Fact]
    public async Task Month_EventLines_MobileTierChip_WhenBetweenMobileAndDesktopCaps()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // 4 events: over the mobile cap (3) but within the desktop cap (5) — only the mobile-tier
        // remainder chip has anything to show; the desktop-tier chip must not render at all (#2014).
        var items = Enumerable.Range(0, 4).Select(i => MakeItem($"Class {i}", today)).ToArray();

        var cut = RenderMonth(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        Assert.Equal(4, todayCell.QuerySelectorAll(".fcal-line").Length);
        Assert.Equal("1 more", todayCell.QuerySelector(".fcal-more--mobile")!.TextContent);
        Assert.Null(todayCell.QuerySelector(".fcal-more--desktop"));
    }

    [Fact]
    public async Task Month_EventLines_ColouredPerFeedType()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var items = new[]
        {
            MakeItem("Class", today, element: null, kind: FeedItemKind.Schedule),
            MakeItem("Payment", today, element: null, kind: FeedItemKind.Payment),
            MakeItem("New student", today, element: null, kind: FeedItemKind.Student),
            // §5 dictates no type colour for Content → keeps the discipline element accent.
            MakeItem("Article", today, element: "fire", kind: FeedItemKind.Content),
        };

        var cut = RenderMonth(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell--today").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        Assert.Single(todayCell.QuerySelectorAll(".fcal-line--take"));
        Assert.Single(todayCell.QuerySelectorAll(".fcal-line--ouchre"));
        Assert.Single(todayCell.QuerySelectorAll(".fcal-line--ai"));
        Assert.Single(todayCell.QuerySelectorAll(".fcal-line--fire"));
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

    [Fact]
    public async Task Month_DateWithItems_OpensMiniMenu()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderMonth([MakeItem("Wood class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        await todayCell.ClickAsync(new());

        Assert.Single(cut.FindAll(".fcal-panel"));
        Assert.Single(cut.FindAll(".fcal-shell--has-panel"));
        Assert.Single(cut.FindAll(".fcal-type-entry"));
    }

    // #2062 — an empty day's drill-in is not a dead end: it carries the note plus an assist CTA that
    // opens the feed (§6a — an empty state always offers a next step).
    [Fact]
    public async Task Month_EmptyDay_DrillInOffersOpenFeedAssist()
    {
        var cut = RenderMonth([]);
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var cell = cut.FindAll(".fcal-cell").First(c => c.GetAttribute("role") == "button");
        await cell.ClickAsync(new());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fcal-panel-empty-msg"));
            Assert.Single(cut.FindAll(".fcal-panel-empty-cta"));
        });

        // The assist actually navigates into the feed, not just renders.
        await cut.Find(".fcal-panel-empty-cta").ClickAsync(new());
        Assert.Contains("/me/feed", cut.Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Month_OnDateClick_FiredWhenDayOpened()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        DateOnly? received = null;

        var cut = RenderMonth([MakeItem("Fire class", today)],
            onDateClick: d => { received = d; return Task.CompletedTask; });

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);

        var todayCell = cut.FindAll(".fcal-cell--today").First();
        await todayCell.ClickAsync(new());

        Assert.NotNull(received);
        Assert.Equal(today, received.Value);
    }

    [Fact]
    public async Task Month_MultipleElements_GroupsTypeEntries()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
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

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-type-entry").Count >= 2);
        Assert.Equal(2, cut.FindAll(".fcal-type-entry").Count);
    }

    [Fact]
    public async Task Month_CloseButton_ClosesPanel()
    {
        var cut = RenderMonth([MakeItem("Earth class", DateOnly.FromDateTime(DateTime.UtcNow))]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find(".fcal-cell--today").ClickAsync(new());
        Assert.Single(cut.FindAll(".fcal-panel"));

        await cut.Find(".fcal-panel-close").ClickAsync(new());

        Assert.Empty(cut.FindAll(".fcal-panel"));
        Assert.Empty(cut.FindAll(".fcal-shell--has-panel"));
    }

    [Fact]
    public async Task Month_OnLoad_SelectsTodayWithDefaultPanel()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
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
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderMonth([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        Assert.Single(cut.FindAll(".fcal-shell--panel-default"));

        await cut.Find(".fcal-cell--today").ClickAsync(new());

        Assert.Empty(cut.FindAll(".fcal-shell--panel-default"));
        Assert.Single(cut.FindAll(".fcal-shell--has-panel"));
        Assert.Single(cut.FindAll(".fcal-panel"));
    }

    // ── Week feed-barrel ───────────────────────────────────────────────────────

    [Fact]
    public async Task Week_RendersFeedBarrel_WithFlowFeedItemRows()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderWeek([MakeItem("Yoga", today), MakeItem("Pilates", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        // The Week barrel composes FlowFeedItem (FlowCard) rows, not a 7-column slot grid.
        Assert.NotEmpty(cut.FindAll(".fcal-week"));
        Assert.Empty(cut.FindAll(".fcal-grid"));
        Assert.Equal(2, cut.FindAll(".fc-card").Count);
        Assert.NotEmpty(cut.FindAll(".fcal-week-day"));
    }

    [Fact]
    public async Task Week_WhenEmpty_StillRendersBarrelWithQuietNote()
    {
        var cut = RenderWeek([]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        Assert.NotEmpty(cut.FindAll(".fcal-week"));
        Assert.Single(cut.FindAll(".fcal-empty-note"));
    }

    [Fact]
    public async Task Week_ItemSelected_FiresOnItemSelected()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        TestCalItem? selected = null;

        var cut = Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>([MakeItem("Yoga", today)]))
            .Add(c => c.OnItemSelected,
                EventCallback.Factory.Create<TestCalItem>(this, i => selected = i)));

        await cut.WaitForStateAsync(() => cut.FindAll(".fc-card").Count > 0);

        await cut.Find(".fc-open").ClickAsync(new());

        Assert.NotNull(selected);
        Assert.Equal("Yoga", selected!.Title);
    }

    [Fact]
    public async Task Week_DateLine_DefaultsToWeekWindowStart()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderWeek([MakeItem("Yoga", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        // Diff.: the DEFAULT (nothing explicitly selected yet) date line shows the window start —
        // this is what #2014 exists to change once a real day is picked, not the shipped default.
        var mondayThisWeek = today.AddDays(-((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7);
        Assert.Contains(mondayThisWeek.ToString("d MMMM"), cut.Find(".fcal-date-line").TextContent);
    }

    [Fact]
    public async Task Week_ClickingDayHeader_UpdatesDateLineToThatDay_NotWindowStart()
    {
        // The week barrel renders a day-header only for days that have items, sorted by date — and the
        // window is Monday-anchored. Anchor the two items to this week's Monday and Wednesday so
        // headers[0]=Monday, headers[1]=Wednesday deterministically, every day of the week (the old
        // today/tomorrow version only lined up when run on a Monday, so it went red at date rollover).
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monday = today.AddDays(-(((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7));
        var wednesday = monday.AddDays(2);
        var cut = RenderWeek([MakeItem("Yoga", monday), MakeItem("Pilates", wednesday)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-dayhdr").Count > 1);

        var headers = cut.FindAll(".fcal-week-dayhdr");
        await headers[1].ClickAsync(new());

        // The date-line reflects the clicked header's day (Wednesday), not the window start (Monday).
        Assert.Contains(wednesday.ToString("d MMMM"), cut.Find(".fcal-date-line").TextContent);
        Assert.DoesNotContain(monday.ToString("d MMMM"), cut.Find(".fcal-date-line").TextContent);
    }

    [Fact]
    public async Task Week_OpeningAnItem_AlsoSelectsItsDay()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderWeek([MakeItem("Yoga", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fc-card").Count > 0);

        await cut.Find(".fc-open").ClickAsync(new());

        Assert.Contains(today.ToString("d MMMM"), cut.Find(".fcal-date-line").TextContent);
    }

    [Fact]
    public async Task Week_PagingToAnotherWeek_ResetsSelectionBackToWindowStart()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderWeek([MakeItem("Yoga", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week-dayhdr").Count > 0);
        await cut.Find(".fcal-week-dayhdr").ClickAsync(new());
        Assert.Contains(today.ToString("d MMMM"), cut.Find(".fcal-date-line").TextContent);

        await cut.FindAll(".fcal-nav-btn").Last().ClickAsync(new());
        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-week").Count > 0);

        // Back to showing the (new) window start, not the previous week's stale selected day.
        Assert.DoesNotContain(today.ToString("d MMMM"), cut.Find(".fcal-date-line").TextContent);
    }

    // ── Header toggle ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Header_Toggle_SwitchesFromMonthToWeek()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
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

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderMonth(
        TestCalItem[] items,
        Func<DateOnly, Task>? onDateClick = null)
    {
        return Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>(items))
            .Add(c => c.OnDateClick,
                onDateClick is not null
                    ? EventCallback.Factory.Create<DateOnly>(this, onDateClick)
                    : EventCallback<DateOnly>.Empty));
    }

    private IRenderedComponent<FlowCalendar<TestCalItem>> RenderWeek(TestCalItem[] items)
    {
        return Render<FlowCalendar<TestCalItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Week)
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>(items)));
    }

    private static TestCalItem MakeItem(
        string title, DateOnly date, string? element = "wood",
        FeedItemKind kind = FeedItemKind.Schedule)
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 10, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), title, start, start.AddHours(1), "Studio", element, 0, null, null, kind);
    }

    private sealed record TestCalItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId, FeedItemKind Kind) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
    }
}
