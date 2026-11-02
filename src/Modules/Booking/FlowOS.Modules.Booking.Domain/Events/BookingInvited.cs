// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// DEC-394 (#9279) — the teacher invited the student to the teacher's own class; the seat is held until ExpiresAtUtc.
// Deliberately NOT BookingCreated / BookingCancelled: those mean a seat was taken or given back with money and queues behind
// them (refunds, the waitlist offer, «нове бронювання» to the host); an invitation never held a paid seat. TenantIdOrNull is the
// tenant of the place when the class sits in a studio's leased hall (DEC-276 variant B), null for a venue-less class.
public sealed record BookingInvited(
    TenantId? TenantIdOrNull,
    BookingId BookingId,
    SlotId SlotId,
    PlatformActorId StudentActorId,
    PlatformActorId TeacherActorId,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(BookingSubject.OfActor(StudentActorId).ToPersonalDataSubject(TenantIdOrNull), "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "Invited")
              .Field("occurred_at", OccurredAtUtc);
}
