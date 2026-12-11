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
    DateTimeOffset? ConfirmedAtUtc,
    // #12666 — the teacher's own abonement the booking was made against; a caller deciding whether to offer a checkout reads it.
    Guid? TeacherMembershipId = null)
{
    public static VenuelessBookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.Subject.AsPlatformActorId().Value,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.TeacherMembershipId);
}
