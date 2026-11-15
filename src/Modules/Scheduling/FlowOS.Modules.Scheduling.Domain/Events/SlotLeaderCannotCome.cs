// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-255 D21-S1 (#10431) — the leader of a class that has not begun said she cannot come. Raised once per report by ScheduleSlot.ReportLeaderCannotCome. It opens the host's
// «Марія не зможе → Замінити» item (the LeaderNeeded item); the leader stays the leader until ScheduleSlot.ReplaceLeader.
public sealed record SlotLeaderCannotCome(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    StudioInstructorId LeaderId,
    DateTimeOffset OccurredAtUtc);
