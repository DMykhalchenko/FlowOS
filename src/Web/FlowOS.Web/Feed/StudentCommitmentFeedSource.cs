// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Web.Attendance;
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
    private readonly ISlotAttendanceProjectionClient _attendance;

    public StudentCommitmentFeedSource(IStudentBookingClient bookings, ISlotAttendanceProjectionClient attendance)
    {
        _bookings = bookings;
        _attendance = attendance;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        // #2965 — key by the ACTOR, not new ClientId(actorId.Value): a booking is stored under the
        // per-tenant CRM client id, so the client resolves the actor to their linked CRM client(s).
        var upcoming = await _bookings.GetUpcomingBookingsAsync(actorId, CancellationToken.None).ConfigureAwait(false);
        var history = await _bookings.GetBookingHistoryAsync(actorId, CancellationToken.None).ConfigureAwait(false);

        // Confirmed on both sides, trimmed to the caller's window, deduped by booking id.
        var bookings = upcoming.Concat(history)
            .Where(b => b.Status == Confirmed)
            .Where(b => b.StartUtc >= from && b.StartUtc < to)
            .DistinctBy(b => b.BookingId)
            .ToList();

        // #3110 — the viewer's OWN participation on a PAST class they booked, projected from the sealed
        // occurrence's part keyed by THIS actor — never inferred from the booking. Only past rows need it
        // (a future class has no attendance), and bookings span studios, so resolve per tenant. Future
        // rows keep ViewerAttendanceMark.Unknown → the plain «Відбулося».
        var now = DateTimeOffset.UtcNow;
        var outcomes = await ResolvePastOutcomesAsync(bookings, now, CancellationToken.None).ConfigureAwait(false);

        return bookings.Select(b => Map(b, actorId, now, outcomes)).ToList<IEventFeedItem>();
    }

    private async Task<IReadOnlyDictionary<(Guid Tenant, Guid Slot), SlotAttendanceOutcome>> ResolvePastOutcomesAsync(
        IReadOnlyList<EnrichedBookingDto> bookings, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var result = new Dictionary<(Guid, Guid), SlotAttendanceOutcome>();
        foreach (var byTenant in bookings.Where(b => b.EndUtc <= now).GroupBy(b => b.TenantId))
        {
            var slotIds = byTenant.Select(b => b.SlotId).Distinct().ToList();
            var perSlot = await _attendance.ForSlotsAsync(byTenant.Key, slotIds, cancellationToken).ConfigureAwait(false);
            foreach (var (slotId, outcome) in perSlot)
                result[(byTenant.Key, slotId)] = outcome;
        }
        return result;
    }

    private static FeedEventItemDto Map(
        EnrichedBookingDto b, PlatformActorId actorId, DateTimeOffset now,
        IReadOnlyDictionary<(Guid Tenant, Guid Slot), SlotAttendanceOutcome> outcomes)
    {
        var pastMark = b.EndUtc <= now && outcomes.TryGetValue((b.TenantId, b.SlotId), out var outcome)
            ? outcome.MarkFor(actorId.Value)
            : ViewerAttendanceMark.Unknown;

        return new FeedEventItemDto(
            SlotId: b.SlotId,
            Title: b.SlotTitle,
            StartUtc: b.StartUtc,
            EndUtc: b.EndUtc,
            StudioName: b.TenantName,
            InstructorDisplayName: string.Empty,
            BookingId: b.BookingId,
            PastMark: pastMark);
    }
}
