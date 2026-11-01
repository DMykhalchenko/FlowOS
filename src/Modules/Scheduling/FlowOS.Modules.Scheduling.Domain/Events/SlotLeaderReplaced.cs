// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-255 D21-S5/S6, DEC-275 — the leader of a class changed before it began. Raised once per slot by ScheduleSlot.ReplaceLeader (a series raises one per
// occurrence it changed). It tells the booked «Веде X · замість Y», opens the free-cancel reason of the family «заняття змінено хостом» and updates the
// Wallet pass. OriginalLeaderId is who was FIRST assigned (kept across further replacements); PreviousLeaderId is who led just before this change.
public sealed record SlotLeaderReplaced(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    StudioInstructorId OriginalLeaderId,
    StudioInstructorId PreviousLeaderId,
    StudioInstructorId NewLeaderId,
    DateTimeOffset OccurredAtUtc);
