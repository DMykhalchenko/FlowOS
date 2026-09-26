// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Queries;

// #6294 — a booking of EITHER subject kind. BookingDto projects ClientId, which throws for a venue-less
// (PlatformActor-subject) booking, and VenuelessBookingDto projects the actor, which throws the other way;
// a teacher's slot set holds both. So the subject is carried as it is stored, and TenantId is null exactly
// when the subject is a platform actor (DEC-119).
public sealed record SlotBookingDto(
    Guid Id,
    Guid? TenantId,
    BookingSubjectKind SubjectKind,
    Guid SubjectId,
    Guid SlotId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    // #6314 — the booking's own timeline, which the «Бронювання» detail sheet renders: stored on the
    // aggregate all along and simply never projected, so a cancelled booking could not say when or why.
    DateTimeOffset? ConfirmedAtUtc = null,
    DateTimeOffset? CancelledAtUtc = null,
    string? CancellationReasonCode = null)
{
    public static SlotBookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.TenantIdOrNull?.Value,
        b.SubjectKind,
        b.SubjectId,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.CancelledAtUtc,
        b.CancellationReasonCode);
}
