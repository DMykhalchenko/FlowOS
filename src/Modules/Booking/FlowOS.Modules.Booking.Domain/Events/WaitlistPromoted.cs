// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #4143 — PromotionExpiresAtUtc rides on the event rather than being re-read from the entry at handler
// time: WaitlistEntry.TryPromote already computes it (now + PromotionWindow), and the Web layer's
// notification handler has no other reason to hold a WaitlistEntry repository. The event is the last
// place the value is known before the notification's copy is written, so it is carried here.
public sealed record WaitlistPromoted(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset PromotionExpiresAtUtc);
