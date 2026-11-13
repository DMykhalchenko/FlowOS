// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #4530 — WasBookingOpen carries the ONE fact this event destroys by raising: Cancel() overwrites
// Status, so afterwards a consumer cannot tell a cancelled DRAFT (a class the studio never published)
// from a cancelled open one. Same additive shape and same reason as ScheduleCreated's Start/End/Location
// (#4409) and ScheduleUpdated (#4438): the consumer would otherwise need a follow-up query that CANNOT
// answer it at all. Announcing a draft's cancellation to a studio's client group tells a room about a
// class it was never told existed, which is exactly the leak the announcement consumer's draft guard
// exists to prevent — and that path is reachable from SlotDetail's «Скасувати» key today.
public sealed record ClassCancelled(
    // #4952 — nullable: a venue-less (tenantless) ScheduleSlot can also be cancelled.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset CancelledAtUtc,
    string ReasonCode,
    bool WasBookingOpen,
    // D52-B1 (#10300) — set only when the class was cancelled by the «мало записів» rule: how many were booked and how many it needed, so the notice to the
    // teacher and the space says «записів 2 з 3» without counting again (the bookings are cancelled by this very event, so a later count would be 0).
    int? BookedCount = null,
    int? MinBookings = null);
