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
public sealed record BookingConfirmed(
    TenantId TenantId,
    BookingId BookingId,
    ClientId ClientId,
    SlotId SlotId,
    Guid? MembershipId,
    bool IsTrial,
    DateTimeOffset OccurredAtUtc);
