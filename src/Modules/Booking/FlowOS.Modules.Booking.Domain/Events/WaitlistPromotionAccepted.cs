// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7322 — the promoted client took the held seat. The booking itself is created by the ordinary booking
// path; this event is what closes the «Взяти місце» ActionItem as done.
public sealed record WaitlistPromotionAccepted(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "booking.waitlist")
              .Field("entry_id", EntryId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "PromotionAccepted")
              .Field("occurred_at", OccurredAtUtc);
}
