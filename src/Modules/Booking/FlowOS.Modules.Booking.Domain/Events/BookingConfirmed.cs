// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #3478 — carries the facts a consumer of a CONFIRMED booking needs, all of them Booking's own: who
// booked, what they booked, and whether a membership already covers it. Before this the event held only
// the booking id, so any consumer had to load the booking back to learn anything about it — and a
// consumer that must re-read the aggregate to understand its own event is an event that did not say
// what happened. The class PRICE is deliberately not here: it belongs to Scheduling, and an event must
// not carry another module's state.
//
// #3674 — IsTrial added for the same reason MembershipId is here: a consumer deciding whether this
// booking owes money cannot see the aggregate's own trial marker unless the event carries it.
// OrderOnBookingConfirmedHandler had two commented guards (membership, zero price) and no way to
// express a third — the field did not exist in the payload, so a free trial on a priced class passed
// both guards and got billed in full.
//
// #3643 (Feature B) — IsDiscountedTrial is a DISTINCT signal from IsTrial, deliberately. IsTrial means
// "claimed as a trial" (provenance) and must keep meaning only that — the two happened to coincide with
// "owes nothing" only because Free was the sole mode this event could carry until now. A consumer that
// billed on `if (payload.IsTrial) return;` would silently stop charging the discounted price the moment a
// Discounted-mode claim also set IsTrial (needed so the once-per-newcomer/discipline guards keep applying
// in Discounted mode too) — the same failure class #3674 fixed, mirrored onto the mode this feature adds.
// The amount itself is NOT carried here, for the same reason the class price already isn't (see the class
// comment above): it belongs to Payments, and OrderOnBookingConfirmedHandler resolves it fresh from
// TenantTrialPolicy at drain time, exactly as it already resolves a priced class's amount from the slot at
// drain time rather than trusting a value baked in at booking time.
public sealed record BookingConfirmed(
    TenantId TenantId,
    BookingId BookingId,
    ClientId ClientId,
    SlotId SlotId,
    Guid? MembershipId,
    bool IsTrial,
    DateTimeOffset OccurredAtUtc,
    bool IsDiscountedTrial = false) : ICarriesPersonalData
{
    // #4618 — the event names the personal data it carries and the CLIENT it is about. This
    // module knows nothing of accounts, and deliberately: whether a person signed in behind
    // this client is CRM's knowledge, resolved later and elsewhere.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "booking.booking")
              .Field("booking_id", BookingId.Value.ToString())
              .Field("slot_id", SlotId.Value.ToString())
              .Field("status", "Confirmed")
              .Field("is_trial", IsTrial ? "true" : "false")
              .Field("occurred_at", OccurredAtUtc);
}
