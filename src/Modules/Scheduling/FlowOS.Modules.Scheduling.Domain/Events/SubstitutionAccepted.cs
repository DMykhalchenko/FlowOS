// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-255 D21-S3 — the teacher accepted. The class changes leader only now: the handler that recorded this also calls ScheduleSlot.ReplaceLeader.
public sealed record SubstitutionAccepted(
    SubstitutionRequestId RequestId,
    TenantId TenantId,
    ScheduleSlotId SlotId,
    PlatformActorId RequestedActorId,
    PlatformActorId RequestedByActorId,
    DateTimeOffset OccurredAt);
