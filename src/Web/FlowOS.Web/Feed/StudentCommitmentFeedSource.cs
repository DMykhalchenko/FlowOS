using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// «Актуальне» commitment source (#2061): a student's OWN bookings ARE their commitments — the spine
// of the consumer feed. Confirmed future bookings sit above «зараз»; the past week's attended
// (also confirmed) bookings scroll below into «Історія» → the «в календар» terminus. Cross-tenant by
// design (#2017); ClientId is the student's own actor id (see IStudentBookingClient).
internal sealed class StudentCommitmentFeedSource
{
    // A commitment is a CONFIRMED booking — symmetric on both sides of «зараз». Anything still
    // Requested (never accepted by the studio) or Cancelled is not a commitment: past Requested must
    // not read as "attended", so we match on Confirmed rather than "not Cancelled". Note (#2061
    // follow-up): a *future* Requested booking is intentionally absent here — pending-confirmation
    // requests surface via the booking flow, not the commitment feed, until confirmed.
    private static readonly string Confirmed = BookingStatus.Confirmed.ToString();

    private readonly IStudentBookingClient _bookings;

    public StudentCommitmentFeedSource(IStudentBookingClient bookings) => _bookings = bookings;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        // #2965 — key by the ACTOR, not new ClientId(actorId.Value): a booking is stored under the
        // per-tenant CRM client id, so the client resolves the actor to their linked CRM client(s).
        var upcoming = await _bookings.GetUpcomingBookingsAsync(actorId, CancellationToken.None).ConfigureAwait(false);
        var history = await _bookings.GetBookingHistoryAsync(actorId, CancellationToken.None).ConfigureAwait(false);

        // Confirmed on both sides, trimmed to the caller's window, deduped by booking id.
        return upcoming.Concat(history)
            .Where(b => b.Status == Confirmed)
            .Where(b => b.StartUtc >= from && b.StartUtc < to)
            .DistinctBy(b => b.BookingId)
            .Select(Map)
            .ToList();
    }

    private static FeedEventItemDto Map(EnrichedBookingDto b) => new(
        SlotId: b.SlotId,
        Title: b.SlotTitle,
        StartUtc: b.StartUtc,
        EndUtc: b.EndUtc,
        StudioName: b.TenantName,
        InstructorDisplayName: string.Empty,
        BookingId: b.BookingId);
}
