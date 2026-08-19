// SPDX-License-Identifier: Apache-2.0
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
    DateTimeOffset OccurredAtUtc);
