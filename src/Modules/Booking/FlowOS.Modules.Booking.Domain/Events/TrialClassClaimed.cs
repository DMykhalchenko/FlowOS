// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #3249 — raised when a booking is created as a trial (Feature A #3238 free, Feature B #3643 discounted).
// A trust "first touch" still seals through the existing attendance pipeline; this event records the claim
// itself. IsDiscountedTrial (#3643) is audit-only here — the field that actually drives billing is on
// BookingConfirmed, since this event fires at REQUEST, before the booking is even confirmed.
public sealed record TrialClassClaimed(
    TenantId TenantId,
    BookingId BookingId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    bool IsDiscountedTrial = false);
