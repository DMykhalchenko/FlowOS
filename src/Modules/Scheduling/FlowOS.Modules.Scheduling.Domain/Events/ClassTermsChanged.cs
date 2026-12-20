// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #8129 (owner 2026-10-20) — the TIME, PLACE or PRICE of a class changed in one edit, so the people booked into it can be told. It exists because ScheduleUpdated
// cannot carry that: it fires up to twice per edit and also from MoveOnline, carries no price and no hall id, and its subscribers (Google Calendar, the studio
// announcement) share one outbox try with any new one. Same reason ClassMovedOnline (#7902) is its own event.
// Raised ONCE per edit, by ScheduleSlot.ConcludeEdit, for a published class that has not started; a draft, a creation-pending slot, a cancelled one, a no-op
// resubmission and a MoveOnline (ClassMovedOnline owns that) raise nothing. It names no person and never the meeting link (INV-SCH-012).
public sealed record ClassTermsChanged(
    // Nullable like every class event (#4952): a venue-less class has no tenant.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    // One id per edit, minted in the aggregate and carried in the payload, so a replayed outbox message keeps it — the consumer's dedup key is built from it.
    Guid ChangeId,
    DateTimeOffset ChangedAtUtc,
    ClassTermsChange Changed,
    DateTimeOffset PreviousStartUtc,
    DateTimeOffset PreviousEndUtc,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    HallId? PreviousHallId,
    HallId? HallId,
    long? PreviousPriceKopecks,
    long? PriceKopecks,
    // #12684 — the address of a class with no hall, before and after. Optional: a message written before them carries none.
    string? PreviousLocation = null,
    string? Location = null);
