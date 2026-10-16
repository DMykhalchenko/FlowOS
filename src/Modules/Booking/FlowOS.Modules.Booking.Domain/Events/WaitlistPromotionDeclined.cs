// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7322 — the promoted client refused the held seat. `FreedBookingId` is the seat that is unanswered again,
// carried for the same reason as on WaitlistPromotionExpired: it must now be offered to the next person.
public sealed record WaitlistPromotionDeclined(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    BookingId FreedBookingId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "booking.waitlist")
              .Field("entry_id", EntryId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "PromotionDeclined")
              .Field("occurred_at", OccurredAtUtc);
}
