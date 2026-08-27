// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #2602 — the offer lapsed and the person is back in the queue. `FreedBookingId` is the seat that is once
// again unanswered: it is the reason this event exists at all, because that seat must now be offered to the
// next person, and nothing else in the system remembers which seat it was.
public sealed record WaitlistPromotionExpired(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    BookingId FreedBookingId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    // #4618 — the event names the personal data it carries and the CLIENT it is about. This
    // module knows nothing of accounts, and deliberately: whether a person signed in behind
    // this client is CRM's knowledge, resolved later and elsewhere.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "booking.waitlist")
              .Field("entry_id", EntryId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "PromotionExpired")
              .Field("occurred_at", OccurredAtUtc);
}
