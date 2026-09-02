// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

public sealed record SlotClaimedByPractitioner(
    // #4952 — nullable: a venue-less (tenantless) ScheduleSlot can also be self-claimed.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    StudioInstructorId InstructorId,
    DateTimeOffset OccurredAtUtc);
