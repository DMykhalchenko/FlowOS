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
