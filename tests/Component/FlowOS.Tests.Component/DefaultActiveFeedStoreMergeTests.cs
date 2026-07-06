using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2061 (b3) — «Актуальне» merges own commitments with tracked open slots. The dedup must not let the
// sparse booking projection blank out a tracked slot's instructor/capacity: a booked tracked slot keeps
// its rich projection AND gains the booked badge.
public sealed class DefaultActiveFeedStoreMergeTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 6, 12, 0, 0, TimeSpan.Zero);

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
