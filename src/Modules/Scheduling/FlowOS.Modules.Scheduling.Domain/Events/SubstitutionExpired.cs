// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-255 D21-S4/K11 — a sweeper moved a Pending request past its deadline to Expired; the class stays with the host in «Потребує дії».
public sealed record SubstitutionExpired(
    SubstitutionRequestId RequestId,
    TenantId TenantId,
    ScheduleSlotId SlotId,
    PlatformActorId RequestedActorId,
    PlatformActorId RequestedByActorId,
    DateTimeOffset OccurredAt);
