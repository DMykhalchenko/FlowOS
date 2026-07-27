using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2061 (b3) — «Актуальне» merges own commitments with tracked open slots. The dedup must not let the
// sparse booking projection blank out a tracked slot's instructor/capacity: a booked tracked slot keeps
// its rich projection AND gains the booked badge.
public sealed class DefaultActiveFeedStoreMergeTests
{

    // #2601 — the door to the trust form. While a class you attended still wants your reflection, the
    // reflection row IS that class in the feed: it replaces the plain attended-booking row rather than
    // sitting beside it, so one class never shows twice saying two different things.
    [Fact]
    public void PendingReflection_SupersedesTheAttendedBookingRowForTheSameClass()
    {
        var slotId = Guid.NewGuid();
        var attended = Item(slotId, "Pilates", Now.AddHours(-2), instructor: "Olena", capacity: 10, bookingId: Guid.NewGuid());
        var reflection = new TrustReflectionFeedItem(
            OccurrenceId: Guid.NewGuid(), SlotId: slotId, ClassTitle: "Pilates",
            StudioName: "Demo S5", SealedAt: Now.AddHours(-1));

        var merged = DefaultActiveFeedStore.MergeReflections([attended], [reflection]);

        var item = Assert.Single(merged);
        Assert.Equal(FeedItemKind.Trust, item.Kind);
        Assert.Equal(reflection.OccurrenceId, item.Id);
    }

    // A class with nothing pending is ordinary history again — the row comes straight back.
    [Fact]
    public void NoPendingReflection_LeavesTheAttendedRowAlone()
    {
        var slotId = Guid.NewGuid();
        var attended = Item(slotId, "Pilates", Now.AddHours(-2), instructor: "Olena", capacity: 10, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeReflections([attended], []);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // A reflection for a class the feed doesn't carry (its booking fell outside the window) still shows:
    // the question does not depend on the answer row being there.
    [Fact]
    public void PendingReflection_WithNoMatchingRow_StillAppears()
    {
        var reflection = new TrustReflectionFeedItem(
            OccurrenceId: Guid.NewGuid(), SlotId: Guid.NewGuid(), ClassTitle: "Pilates",
            StudioName: "Demo S5", SealedAt: Now.AddHours(-1));

        var merged = DefaultActiveFeedStore.MergeReflections([], [reflection]);

        Assert.Equal(reflection.OccurrenceId, Assert.Single(merged).Id);
    }

    private static readonly DateTimeOffset Now = new(2026, 7, 6, 12, 0, 0, TimeSpan.Zero);

    // #2100 — «Актуальне» is role-scoped by the active facet: teacher → own led classes, host → own
    // studio events, student → own bookings ∪ tracked. ResolveRoles adds only the active facet's role.
    [Fact]
    public void ActualFacet_IsScopedToTheActiveRole()
    {
        Assert.Equal(FeedRole.Student, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student], hasTenant: false));
        Assert.Equal(FeedRole.Teacher, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student, FlowOSRoles.Teacher], hasTenant: true));
        Assert.Equal(FeedRole.Host, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student, FlowOSRoles.Host], hasTenant: true));
        // Host without a tenant context can't scope a studio feed → falls back to the student aggregate.
        Assert.Equal(FeedRole.Student, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student, FlowOSRoles.Host], hasTenant: false));
    }

    // #2321 — AggregateAsync (the /calendar dock destination's source) must strip tracked content only
    // when the "actual" group's resolved facet is genuinely Student; for Teacher/Host the same group id
    // is bound to a pure own-commitments source with nothing tracked to strip. A prior version checked
    // the group's static descriptor Role (always FeedRole.Student for this id) instead of the resolved
    // facet, silently discarding the teacher's/host's own commitments from /calendar every time.
    [Fact]
    public void ShouldStripTrackedContent_OnlyForTheActualGroupWhenFacetIsStudent()
    {
        Assert.True(DefaultActiveFeedStore.ShouldStripTrackedContent(FeedGroupPolicy.ActualId, FeedRole.Student));
        Assert.False(DefaultActiveFeedStore.ShouldStripTrackedContent(FeedGroupPolicy.ActualId, FeedRole.Teacher));
        Assert.False(DefaultActiveFeedStore.ShouldStripTrackedContent(FeedGroupPolicy.ActualId, FeedRole.Host));
        // A different group id (e.g. "Розклад"/"Студія") is never stripped, regardless of facet — those
        // are already pure own-content sources by construction, not the tracked-merge Actual source.
        Assert.False(DefaultActiveFeedStore.ShouldStripTrackedContent(FeedGroupPolicy.ScheduleId, FeedRole.Student));
    }

    [Fact]
    public void BookedTrackedSlot_KeepsInstructorAndCapacity_AndGainsBookingBadge()
    {
        var slotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        // Tracked: rich (instructor + capacity), no booking. Commitment: same slot, sparse, has booking.
        var tracked = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var commitment = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: bookingId);

        var merged = DefaultActiveFeedStore.MergeActual([commitment], [tracked]);

        var item = Assert.Single(merged);
        Assert.Equal(bookingId, item.BookingId);       // booked badge preserved
        Assert.Equal("Olena", item.InstructorName);    // rich instructor NOT blanked by the sparse booking
        Assert.Equal(12, item.CapacityTotal);
    }

    // #3288 — two CONFIRMED bookings on one slot killed the whole «Актуальне»: the merge keyed a
    // Dictionary by slot id, so the duplicate threw ArgumentException before the .DistinctBy on the very
    // next line could dedupe it — and this merge is the one step in ActualAsync that is NOT wrapped in
    // SafeLoadAsync, so the screen went to «Не вдалося завантажити події» and stayed there. Reproduced
    // live as s8.student1@demo.flowos.ua; the state is creatable because the duplicate guard is
    // check-then-act with no unique index behind it.
    [Fact]
    public void TwoBookingsOnOneSlot_RenderOnce_InsteadOfKillingTheFeed()
    {
        var slotId = Guid.NewGuid();
        var first = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());
        var second = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeActual([first, second], []);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // The same collision reached through the tracked half: the duplicate commitment must still not throw,
    // and the tracked slot must keep its rich projection and gain a booking badge.
    [Fact]
    public void TwoBookingsOnOneTrackedSlot_KeepTheRichProjection_AndDoNotThrow()
    {
        var slotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var tracked = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var first = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: bookingId);
        var second = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeActual([first, second], [tracked]);

        var item = Assert.Single(merged);
        Assert.Equal("Olena", item.InstructorName);
        Assert.NotNull(item.BookingId);
    }

    [Fact]
    public void OwnBookingWithNoTrackedTwin_StillAppears()
    {
        var pastAttended = Item(Guid.NewGuid(), "Past Class", Now.AddDays(-2), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeActual([pastAttended], []);

        Assert.Equal("Past Class", Assert.Single(merged).Title);
    }

    [Fact]
    public void TrackedSlotNotBooked_AppearsUnbooked()
    {
        var open = Item(Guid.NewGuid(), "Open Slot", Now.AddDays(1), instructor: "Ihor", capacity: 8, bookingId: null);

        var merged = DefaultActiveFeedStore.MergeActual([], [open]);

        Assert.Null(Assert.Single(merged).BookingId);
    }

    // #2188 (TRC-FOLLOW-001) — the «відстежувані» leg and the «Мої вчителі» leg both read FollowEdge
    // (the student→teacher edge was retired in #2191). A followed teacher's slot therefore arrives from
    // two tracked legs; MergeActual must dedup it to one item so it never double-renders in Актуальне.
    [Fact]
    public void SameSlotFromTwoTrackedLegs_DedupsToOne()
    {
        var slotId = Guid.NewGuid();
        var fromTeacherLeg = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var fromFollowedActorLeg = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);

        var merged = DefaultActiveFeedStore.MergeActual([], [fromTeacherLeg, fromFollowedActorLeg]);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // #2937 — the calendar is an ALLOWLIST of the three time-axis event roles; every other cell is a
    // person/payment/document/relationship, not an event at an instant, and must be kept off the calendar
    // or its row masquerades as an event and opens «event not found» (the «Практики»/Practitioners leak).
    // Enumerating EVERY FeedRole guards the whole class: a new non-event cell added later fails here unless
    // it is also excluded — a denylist would have silently let it through, which is how #2937 happened.
    [Fact]
    public void IsCalendarEventRole_IsExactlyTheThreeTimeAxisGroups()
    {
        foreach (var role in Enum.GetValues<FeedRole>())
        {
            var isEvent = role is FeedRole.Student or FeedRole.Teacher or FeedRole.Host;
            Assert.Equal(isEvent, DefaultActiveFeedStore.IsCalendarEventRole(role));
        }

        // The specific #2937 regression: the «Практики» person-cell must never reach the calendar.
        Assert.False(DefaultActiveFeedStore.IsCalendarEventRole(FeedRole.Practitioners));
    }

    private static TestItem Item(Guid id, string title, DateTimeOffset start, string? instructor, int capacity, Guid? bookingId)
        => new(id, title, start, start.AddHours(1), "Studio", instructor, capacity, bookingId);

    private sealed record TestItem(
        Guid Id, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? Instructor, int CapacityTotal, Guid? BookingId) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        string? IEventFeedItem.InstructorName => Instructor;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
        int? IEventFeedItem.CapacityBooked => null;
    }
}
