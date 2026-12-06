// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// D52-X69 (#12188) — the person kept the booking as it was («Залишити як є»); the held seat is free again and nothing is refunded.
// Deliberately NOT BookingInvitation* / BookingCreated / BookingCancelled: the consumers of those act on an invitation of a teacher or on a paid seat,
// and a transfer proposal is neither (a transition inherits every consumer of its event). The held seat is in the NEW class; the booking being moved is
// FromBookingId and stays as it was until the person agrees. TenantIdOrNull is the tenant of the NEW class's place, null for a venue-less class.
public sealed record BookingTransferDeclined(
    TenantId? TenantIdOrNull,
    BookingId BookingId,
    SlotId SlotId,
    BookingId FromBookingId,
    BookingSubject Subject,
    PlatformActorId AnswerActorId,
    PlatformActorId HostActorId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(Subject.ToPersonalDataSubject(TenantIdOrNull), "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("from_booking_id", FromBookingId.Value.ToString())
              .Field("status", "TransferDeclined")
              .Field("occurred_at", OccurredAtUtc);
}
