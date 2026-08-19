// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-032: raised when a practitioner consents to link their PlatformActorId to a studio roster entry.
public sealed record InstructorActorLinked(
    TenantId TenantId,
    StudioInstructorId InstructorId,
    PlatformActorId LinkedActorId,
    DateTimeOffset OccurredAtUtc);
