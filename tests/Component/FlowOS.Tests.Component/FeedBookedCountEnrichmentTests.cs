using FlowOS.Web.Feed;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;

namespace FlowOS.Tests.Component;

// #3191 — «Актуальне» slot cards showed «N місць» (total) but never «X of N» booked, because CapacityBooked
// was null on every source but Discover, so booking a class changed nothing on its row. The count is now
// filled by a post-merge enrichment; ApplyBookedCounts is its pure re-projection, tested here without a DB.
public sealed class FeedBookedCountEnrichmentTests
{
    private static readonly DateTimeOffset When = new(2026, 7, 21, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StampsConfirmedCount_OnBothCapacityBearingSlotDtos()
    {
        var scheduled = Guid.NewGuid();   // FeedEventItemDto — a schedule / booked-tracked (AsBooked) row
        var tracked = Guid.NewGuid();     // StudentFeedItemDto — an unbooked tracked open slot

        IReadOnlyList<IEventFeedItem> feed =
        [
            new FeedEventItemDto(scheduled, "Yoga", When, When.AddHours(1), "Studio", "Ira", CapacityTotal: 10),
            new StudentFeedItemDto(tracked, "Pilates", When, When.AddHours(1), "Studio", "Ira", CapacityTotal: 8),
        ];

        var result = DefaultActiveFeedStore.ApplyBookedCounts(feed, new Dictionary<Guid, int> { [scheduled] = 3, [tracked] = 8 });

        Assert.Equal(3, ((FeedEventItemDto)result[0]).CapacityBooked);
        Assert.Equal(8, ((StudentFeedItemDto)result[1]).CapacityBooked);
    }

    // #8163 / C7 — the calendar's «Роль»: the facet an event was loaded through decides it, and a followed class the student has not booked has none.
    [Fact]
    public void TheCalendarRole_IsTheFacetsOwn_AndOnlyABookedClassIsAttended()
    {
        var booked = new FeedEventItemDto(Guid.NewGuid(), "Yoga", When, When.AddHours(1), "Studio", "Ira", BookingId: Guid.NewGuid());
        var followed = new FeedEventItemDto(Guid.NewGuid(), "Pilates", When, When.AddHours(1), "Studio", "Ira");
        IReadOnlyList<IEventFeedItem> items = [booked, followed];

        Assert.Equal([CalendarEventRole.Teaching, CalendarEventRole.Teaching], DefaultActiveFeedStore.WithRole(items, FeedRole.Teacher).Select(i => i.CalendarRole));
        Assert.Equal([CalendarEventRole.OwnSpace, CalendarEventRole.OwnSpace], DefaultActiveFeedStore.WithRole(items, FeedRole.Host).Select(i => i.CalendarRole));
        Assert.Equal([CalendarEventRole.Attending, null], DefaultActiveFeedStore.WithRole(items, FeedRole.Student).Select(i => i.CalendarRole));
        Assert.Equal([null, null], DefaultActiveFeedStore.WithRole(items, FeedRole.Slots).Select(i => i.CalendarRole));
    }

    [Fact]
    public void StampsTheQueueCount_OnAFullClass_ZeroWhereNobodyWaits_AndNothingOnAClassWithRoom()
    {
        var waited = Guid.NewGuid();
        var clear = Guid.NewGuid();
        IReadOnlyList<IEventFeedItem> feed =
        [
            new FeedEventItemDto(waited, "Yoga", When, When.AddHours(1), "Studio", "Ira", CapacityTotal: 10, CapacityBooked: 10),
            new FeedEventItemDto(clear, "Yoga", When, When.AddHours(1), "Studio", "Ira", CapacityTotal: 10, CapacityBooked: 10),
            new FeedEventItemDto(Guid.NewGuid(), "Open day", When, When.AddHours(1), "Studio", "Ira"),
        ];

        var result = DefaultActiveFeedStore.ApplyQueueCounts(feed, new Dictionary<Guid, int> { [waited] = 4 });

        Assert.Equal(4, ((FeedEventItemDto)result[0]).QueueCount);
        Assert.Equal(0, ((FeedEventItemDto)result[1]).QueueCount);
        Assert.Null(((FeedEventItemDto)result[2]).QueueCount);

        var withRoom = DefaultActiveFeedStore.ApplyQueueCounts(
            [new FeedEventItemDto(waited, "Yoga", When, When.AddHours(1), "Studio", "Ira", CapacityTotal: 10, CapacityBooked: 9)],
            new Dictionary<Guid, int> { [waited] = 4 });
        Assert.Null(((FeedEventItemDto)withRoom[0]).QueueCount);
    }

    [Fact]
    public void ASlotWithNoConfirmedBooking_ReadsAsZero_NotNull()
    {
        // Absent from the count map = nobody booked yet. The card should say «0 of N», which is the truth —
        // NOT fall back to the total-only «N spots» (that was the bug: no count at all).
        var slot = Guid.NewGuid();
        IReadOnlyList<IEventFeedItem> feed = [new FeedEventItemDto(slot, "Yoga", When, When.AddHours(1), "S", "I", CapacityTotal: 10)];

        var result = DefaultActiveFeedStore.ApplyBookedCounts(feed, new Dictionary<Guid, int>());

        Assert.Equal(0, ((FeedEventItemDto)result[0]).CapacityBooked);
    }

    [Fact]
    public void OwnBookingRow_WithNoCapacity_IsLeftUntouched()
    {
        // The documented caveat: an own-booking row carries CapacityTotal == 0 (its read-model holds no
        // capacity), so FlowCard cannot show a count for it — it must stay null, not become «0 of 0».
        var slot = Guid.NewGuid();
        IReadOnlyList<IEventFeedItem> feed =
            [new FeedEventItemDto(slot, "Yoga", When, When.AddHours(1), "S", "I", CapacityTotal: 0, BookingId: Guid.NewGuid())];

        var result = DefaultActiveFeedStore.ApplyBookedCounts(feed, new Dictionary<Guid, int> { [slot] = 3 });

        Assert.Null(((FeedEventItemDto)result[0]).CapacityBooked);
    }
}
