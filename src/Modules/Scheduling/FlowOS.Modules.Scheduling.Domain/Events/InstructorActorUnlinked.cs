// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #4390 — raised when a StudioCollaboration ends and the roster entry it was consent-linked to
// (DEC-032) must stop being selectable/bookable as that actor.
public sealed record InstructorActorUnlinked(
    TenantId TenantId,
    StudioInstructorId InstructorId,
    PlatformActorId UnlinkedActorId,
    DateTimeOffset OccurredAtUtc);
