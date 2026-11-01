// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-255 D21-S3 — a teacher is asked to take over a class (or the rest of a series). Opens her ActionItem «Марія просить замінити» with the deadline.
public sealed record SubstitutionRequested(
    SubstitutionRequestId RequestId,
    TenantId TenantId,
    ScheduleSlotId SlotId,
    SubstitutionScope Scope,
    PlatformActorId RequestedActorId,
    PlatformActorId RequestedByActorId,
    DateTimeOffset ResponseDeadlineUtc,
    DateTimeOffset OccurredAt);
