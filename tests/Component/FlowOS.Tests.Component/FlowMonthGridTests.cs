using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class FlowMonthGridTests : FlowOSTestContext
{
    [Fact]
    public async Task MonthGrid_ShowsSevenDayHeadersAndCellRange()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var item = MakeItem("Class", today);
        var cut = RenderGrid([item]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-day-hdr").Count == 7);

        Assert.Equal(7, cut.FindAll(".mg-day-hdr").Count);
        var cells = cut.FindAll(".mg-cell").Count;
        Assert.True(cells is >= 28 and <= 42, $"Expected 28–42 cells, got {cells}");
    }

    [Fact]
    public async Task MonthGrid_WhenEmpty_StillRendersGridWithQuietNote()
    {
        var cut = RenderGrid([]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-day-hdr").Count == 7);

        // The grid scaffold (headers + day cells) stays rendered even with no events...
        Assert.Equal(7, cut.FindAll(".mg-day-hdr").Count);
        Assert.True(cut.FindAll(".mg-cell").Count >= 28);
        // ...and the empty message is a quiet note, not a full-screen replacement of the grid.
        Assert.Single(cut.FindAll(".mg-empty-note"));
        Assert.Empty(cut.FindAll(".mg-empty"));
    }

    [Fact]
    public async Task MonthGrid_PrevNav_TriggersReload()
    {
        int loadCount = 0;
        var cut = Render<FlowMonthGrid<TestCalItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
            {
                loadCount++;
                return Task.FromResult<IReadOnlyList<TestCalItem>>([]);
            }));

        await cut.WaitForStateAsync(() => loadCount >= 1);
        var before = loadCount;

        await cut.FindAll(".mg-nav-btn").First().ClickAsync(new());
        await cut.WaitForStateAsync(() => loadCount > before);

        Assert.True(loadCount > before);
    }

    [Fact]
    public async Task MonthGrid_DateWithItems_OpensMiniMenu()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var item = MakeItem("Wood class", today);

        var cut = RenderGrid([item]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);

        var todayCell = cut.FindAll(".mg-cell--today").First();
        await todayCell.ClickAsync(new());

        Assert.Single(cut.FindAll(".mg-panel"));
        // The sheet pushes the calendar (no overlay scrim — component-canon §5).
        Assert.Empty(cut.FindAll(".mg-backdrop"));
        Assert.Single(cut.FindAll(".mg-shell--has-panel"));
        Assert.Single(cut.FindAll(".mg-type-entry"));
    }

    [Fact]
    public async Task MonthGrid_EmptyDate_OpensEmptyPanel()
    {
        var item = MakeItem("Wood class", DateOnly.FromDateTime(DateTime.UtcNow));

        var cut = RenderGrid([item]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);

        // Click a cell that is NOT today (which has the item) — find an "other month" cell
        // or any cell with no mg-marks that isn't today.
        var emptyCell = cut.FindAll(".mg-cell")
            .FirstOrDefault(c => !c.ClassList.Contains("mg-cell--today")
                               && c.QuerySelectorAll(".mg-marks").Length == 0);

        if (emptyCell is null) return; // no empty cell in current grid — skip

        await emptyCell.ClickAsync(new());

        Assert.NotEmpty(cut.FindAll(".mg-panel"));
    }

    [Fact]
    public async Task MonthGrid_OnDateClick_FiredWhenDayOpened()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var item = MakeItem("Fire class", today);
        DateOnly? received = null;

        var cut = RenderGrid([item], onDateClick: d => { received = d; return Task.CompletedTask; });

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);

        var todayCell = cut.FindAll(".mg-cell--today").First();
        await todayCell.ClickAsync(new());

        Assert.NotNull(received);
        Assert.Equal(today, received.Value);
    }

    [Fact]
    public async Task MonthGrid_MultipleElements_GroupsTypeEntries()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var items = new[]
        {
            MakeItem("Wood A", today, "wood"),
            MakeItem("Wood B", today, "wood"),
            MakeItem("Fire C", today, "fire"),
        };

        var cut = RenderGrid(items);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);

        var todayCell = cut.FindAll(".mg-cell--today").First();
        await todayCell.ClickAsync(new());

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-type-entry").Count >= 2);

        Assert.Equal(2, cut.FindAll(".mg-type-entry").Count);
    }

    [Fact]
    public async Task MonthGrid_CloseButton_ClosesPanel()
    {
        var item = MakeItem("Earth class", DateOnly.FromDateTime(DateTime.UtcNow));

        var cut = RenderGrid([item]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);
        await cut.Find(".mg-cell--today").ClickAsync(new());
        Assert.Single(cut.FindAll(".mg-panel"));

        // No backdrop scrim now (the sheet pushes, not overlays) — close via the × key.
        await cut.Find(".mg-panel-close").ClickAsync(new());

        Assert.Empty(cut.FindAll(".mg-panel"));
        Assert.Empty(cut.FindAll(".mg-shell--has-panel"));
    }

    [Fact]
    public async Task MonthGrid_OnLoad_SelectsTodayWithDefaultPanel()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderGrid([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);

        // Today is pre-selected on open (calendar canon — focus the nearest event) ...
        var selected = cut.FindAll(".mg-cell--selected");
        Assert.Single(selected);
        Assert.Contains("mg-cell--today", selected[0].ClassList);
        // ... and surfaced as the default panel: master-detail on wide; CSS keeps the mobile sheet
        // closed (the --panel-default marker drives that). #1779
        Assert.Single(cut.FindAll(".mg-panel"));
        Assert.Single(cut.FindAll(".mg-shell--panel-default"));
    }

    [Fact]
    public async Task MonthGrid_TappingDefaultToday_PromotesToUserPanel()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cut = RenderGrid([MakeItem("Class", today)]);

        await cut.WaitForStateAsync(() => cut.FindAll(".mg-cell").Count > 0);
        Assert.Single(cut.FindAll(".mg-shell--panel-default"));

        // Tapping the default-selected today opens it as a user panel (so the mobile sheet appears)
        // rather than toggling the selection shut. #1779
        await cut.Find(".mg-cell--today").ClickAsync(new());

        Assert.Empty(cut.FindAll(".mg-shell--panel-default"));
        Assert.Single(cut.FindAll(".mg-shell--has-panel"));
        Assert.Single(cut.FindAll(".mg-panel"));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private IRenderedComponent<FlowMonthGrid<TestCalItem>> RenderGrid(
        TestCalItem[] items,
        Func<DateOnly, Task>? onDateClick = null)
    {
        return Render<FlowMonthGrid<TestCalItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestCalItem>>(items))
            .Add(c => c.OnDateClick,
                onDateClick is not null
                    ? EventCallback.Factory.Create<DateOnly>(this, onDateClick)
                    : EventCallback<DateOnly>.Empty));
    }

    private static TestCalItem MakeItem(
        string title, DateOnly date, string? element = "wood")
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 10, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), title, start, start.AddHours(1), "Studio", element, 0, null, null);
    }

    private sealed record TestCalItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
    }
}
