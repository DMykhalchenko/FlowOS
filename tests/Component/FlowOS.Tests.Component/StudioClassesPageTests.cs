using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2846 — the public discovery agenda: the four capacity states derived from the domain facts
// (PublicClassSlot.Status + Capacity − BookedCount), text + colour, cancelled inert, bookable states
// deep-linking to /s/{slug}/book/{id}.
public sealed class StudioClassesPageTests : FlowOSTestContext
{
    private static readonly Guid OpenId = Guid.NewGuid();
    private static readonly Guid FillingId = Guid.NewGuid();
    private static readonly Guid FullId = Guid.NewGuid();
    private static readonly Guid CancelledId = Guid.NewGuid();

    private IRenderedComponent<StudioClassesPage> RenderPage(params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots));
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    private static PublicClassSlot Slot(Guid id, int capacity, int booked, PublicClassStatus status) =>
        new(id, $"Class {id.ToString()[..4]}", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            capacity, booked, status);

    [Fact]
    public void SpotsLeft_ShowsAvailableCount_AndBookLink()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Contains("7 / 10", cut.Markup);                                  // available / capacity
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void FillingUp_WarmsAndStillBooks()
    {
        var cut = RenderPage(Slot(FillingId, capacity: 10, booked: 9, PublicClassStatus.Open)); // 1 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--urgent")));
        Assert.Single(cut.FindAll(".cls-spots--urgent"));
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{FillingId}");
    }

    [Fact]
    public void Full_ShowsJoinWaitlist_AndKeepsTheBookRoute()
    {
        var cut = RenderPage(Slot(FullId, capacity: 10, booked: 10, PublicClassStatus.Open)); // 0 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-spots--full")));
        // Full still links to the book route — the booking page owns the waitlist branch.
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{FullId}");
    }

    [Fact]
    public void Cancelled_IsInert_NoBookLink()
    {
        var cut = RenderPage(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--cancelled")));
        Assert.Single(cut.FindAll(".cls-spots--cancelled"));
        Assert.Empty(cut.FindAll("a.cls-book-btn"));                            // inert — no book affordance
    }

    [Fact]
    public void EmptyWindow_ShowsMessageWithAction_NotABlankList()
    {
        var cut = RenderPage(); // no slots

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-empty")));
        Assert.Single(cut.FindAll(".cls-empty-action"));                        // the one relevant next action
    }

    [Fact]
    public void NotFound_WhenStudioSlugDoesNotResolve()
    {
        // The fake returns a null studio name → not-found branch.
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], resolves: false));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "nope"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-not-found")));
    }

    // ── S3: week + month views + switcher. A slot at noon today is deterministically inside both the
    //    current week (Monday-first) and the current month grid, whatever the run date/timezone. ──

    private static PublicClassSlot SlotToday(Guid id, int capacity, int booked, PublicClassStatus status)
    {
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(12), TimeSpan.Zero);
        return new(id, $"Class {id.ToString()[..4]}", start, start.AddHours(1), capacity, booked, status);
    }

    // Clicks a switcher segment (0 = Week, 1 = Month, 2 = List) and waits for the view to render.
    private static void SwitchTo(IRenderedComponent<StudioClassesPage> cut, int index)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-switcher button.seg-item")));
        cut.FindAll(".cls-switcher button.seg-item")[index].Click();
    }

    [Fact]
    public void Agenda_IsTheDefaultView_TheGridsAreNotInTheDom()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda")));
        Assert.Empty(cut.FindAll(".cls-week-grid"));   // only the active view is rendered
        Assert.Empty(cut.FindAll(".cls-month-grid"));
    }

    [Fact]
    public void Switcher_OffersThreeSegments()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cls-switcher button.seg-item").Count));
    }

    [Fact]
    public void WeekView_RendersSevenColumns_WithABookableSlot()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 0); // Week

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".cls-week-col").Count));
        Assert.Single(cut.FindAll(".cls-week-row"));
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void WeekRow_ShowsTheSameCapacityState_Full()
    {
        var cut = RenderPage(SlotToday(FullId, 10, 10, PublicClassStatus.Open)); // 0 left

        SwitchTo(cut, 0);

        // The capacity state is derived once and rendered identically in the week row.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row .cls-spots--full")));
    }

    [Fact]
    public void WeekRow_Cancelled_IsInert_NoBookLink()
    {
        var cut = RenderPage(SlotToday(CancelledId, 10, 2, PublicClassStatus.Cancelled));

        SwitchTo(cut, 0);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row--cancelled")));
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    [Fact]
    public void MonthView_ShowsDayDensity_AndTappingADayOpensItsAgenda()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Equal(42, cut.FindAll(".cls-month-cell").Count));
        Assert.Single(cut.FindAll(".cls-month-density"));                    // one day carries a class

        // Tap the day that has classes → its agenda panel opens with the bookable card.
        cut.FindAll(".cls-month-cell").First(c => c.QuerySelector(".cls-month-density") is not null).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .cls-card")));
        Assert.Contains(cut.FindAll(".cls-month-panel a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    private sealed class FakePublicScheduleClient(PublicClassSlot[] slots, bool resolves = true) : IPublicScheduleClient
    {
        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>)>(resolves ? ("Demo Studio", slots) : (null, []));

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>(("Demo Studio", []));

        public Task<PublicSlotDetail?> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<PublicSlotDetail?>(null);

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioNapProfile?>(null);
    }
}
