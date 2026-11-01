// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// The host withdrew a Pending request (to ask another teacher). Closes the asked teacher's ActionItem.
public sealed record SubstitutionCancelled(
    SubstitutionRequestId RequestId,
    TenantId TenantId,
    ScheduleSlotId SlotId,
    PlatformActorId RequestedActorId,
    DateTimeOffset OccurredAt);
