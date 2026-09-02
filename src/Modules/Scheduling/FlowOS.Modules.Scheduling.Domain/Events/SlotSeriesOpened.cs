// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #4599 — the batch-level fact CreateSlotSeriesHandler raises once for a multi-occurrence series it opens
// for booking, replacing what would otherwise be one BookingOpened per occurrence (an N-week series
// posting N near-identical "new class" announcements to every studio group, silently dropped past
// Telegram's per-chat rate limit once one existed). Every occurrence still transitions to BookingOpen and
// still raises its own BookingOpened — this event carries no state the aggregate lacks, only the fact that
// a GROUP of them was opened together.
//
// Hung on the FIRST occurrence's ScheduleSlot rather than a dedicated aggregate: no aggregate persists
// "the series" itself (RecurrenceGroupId links independent ScheduleSlot rows; it does not own them), and
// the first occurrence is the one already tracked by this SaveChanges.
public sealed record SlotSeriesOpened(
    // #4952 — nullable: a venue-less (tenantless) series can also open together.
    TenantId? TenantId,
    Guid RecurrenceGroupId,
    ScheduleSlotId FirstSlotId,
    string Title,
    DateTimeOffset FirstOccurrenceStartUtc,
    int OccurrenceCount,
    DateTimeOffset OccurredAtUtc);
