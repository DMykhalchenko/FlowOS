// SPDX-License-Identifier: Apache-2.0
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Queries;

// #5159 — BookingDto cannot represent a venue-less booking: it projects b.ClientId, which throws for a
// PlatformActor-subject booking (BookingSubject.AsClientId). This carries the actor instead.
public sealed record VenuelessBookingDto(
    Guid Id,
    Guid ParticipantActorId,
    Guid SlotId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ConfirmedAtUtc)
{
    public static VenuelessBookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.Subject.AsPlatformActorId().Value,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc);
}
