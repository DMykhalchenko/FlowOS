using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #3249 — raised when a booking is created as a free trial (Feature A, #3238). A trust "first touch"
// still seals through the existing attendance pipeline; this event records the claim itself.
public sealed record TrialClassClaimed(
    TenantId TenantId,
    BookingId BookingId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc);
