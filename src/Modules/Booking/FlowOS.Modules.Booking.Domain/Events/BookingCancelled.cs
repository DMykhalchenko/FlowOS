// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// ClientId and SlotId are here because of #2559, and their ABSENCE is why nothing could react to a
// cancellation: its sibling BookingCreated has carried both from the start, and this one said only
// "some booking was cancelled, for this reason". AN EVENT THAT DOES NOT SAY WHICH SEAT FREED UP IS AN
// EVENT NOBODY CAN ANSWER — and for as long as it said nothing, the waitlist behind that seat was
// never offered it.
//
// The two events belong to one aggregate and diverged anyway, which is the one thing a class diagram
// shows and reading a file at a time does not.
public sealed record BookingCancelled(
    TenantId TenantId,
    BookingId BookingId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    string ReasonCode) : ICarriesPersonalData
{
    // #4618 — the event names the personal data it carries and the CLIENT it is about. This
    // module knows nothing of accounts, and deliberately: whether a person signed in behind
    // this client is CRM's knowledge, resolved later and elsewhere.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "Cancelled")
              .Field("reason_code", ReasonCode)
              .Field("occurred_at", OccurredAtUtc);
}
