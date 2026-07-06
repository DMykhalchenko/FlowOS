using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2061 (b3) — «Актуальне» is a commitment aggregate: a student's OWN bookings ARE their commitments.
// The source unions confirmed-future (upcoming) with past-attended (history minus cancellations),
// windowed and deduped, so Актуальне gains a real past-week half below «зараз».
public sealed class StudentCommitmentFeedSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Commitments_UnionUpcomingAndPastAttended_ConfirmedOnly_WithinWindow()
    {
        var pastAttended = Booking("Past Vinyasa", Now.AddDays(-2), "Confirmed");
        var cancelled = Booking("Cancelled Pilates", Now.AddDays(-1), "Cancelled");
        var pastRequested = Booking("Never Confirmed", Now.AddDays(-3), "Requested"); // requested, never accepted
        var farPast = Booking("Old Class", Now.AddDays(-30), "Confirmed"); // outside now-7 window
        var upcomingA = Booking("Tomorrow Yoga", Now.AddDays(1), "Confirmed");
        var upcomingB = Booking("Later Yoga", Now.AddDays(3), "Confirmed");

        var source = new StudentCommitmentFeedSource(new FakeBookingClient
        {
            Upcoming = [upcomingA, upcomingB],
            History = [pastAttended, cancelled, pastRequested, farPast],
        });

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        var titles = items.Select(i => i.Title).ToHashSet();
        Assert.Equal(3, items.Count);
        Assert.Contains("Tomorrow Yoga", titles);
        Assert.Contains("Later Yoga", titles);
        Assert.Contains("Past Vinyasa", titles);
        Assert.DoesNotContain("Cancelled Pilates", titles);  // cancelled is no longer a commitment
        Assert.DoesNotContain("Never Confirmed", titles);    // past Requested never attended → not a commitment
        Assert.DoesNotContain("Old Class", titles);          // outside the ±7d window
    }

    [Fact]
    public async Task Commitment_CarriesBookingId_SoTheCardShowsBooked()
    {
        var booked = Booking("Booked Flow", Now.AddDays(1), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [booked] });

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        Assert.Equal(booked.BookingId, Assert.Single(items).BookingId);
    }

    [Fact]
    public async Task DuplicateBooking_AcrossUpcomingAndHistory_IsDeduped()
    {
        var dupe = Booking("Straddler", Now.AddDays(1), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient
        {
            Upcoming = [dupe],
            History = [dupe],
        });

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        Assert.Single(items);
    }

    private static EnrichedBookingDto Booking(string title, DateTimeOffset start, string status) => new(
        BookingId: Guid.NewGuid(),
        TenantId: Guid.NewGuid(),
        TenantName: "Studio",
        SlotId: Guid.NewGuid(),
        SlotTitle: title,
        StartUtc: start,
        EndUtc: start.AddHours(1),
        Status: status,
        ConfirmedAtUtc: status == "Confirmed" ? start.AddDays(-3) : null,
        CancelledAtUtc: status == "Cancelled" ? start.AddDays(-3) : null,
        CancellationReasonCode: null);

    private sealed class FakeBookingClient : IStudentBookingClient
    {
        public IReadOnlyList<EnrichedBookingDto> Upcoming { get; init; } = [];
        public IReadOnlyList<EnrichedBookingDto> History { get; init; } = [];

        public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(ClientId clientId, CancellationToken cancellationToken)
            => Task.FromResult(Upcoming);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(ClientId clientId, CancellationToken cancellationToken)
            => Task.FromResult(History);
    }
}
