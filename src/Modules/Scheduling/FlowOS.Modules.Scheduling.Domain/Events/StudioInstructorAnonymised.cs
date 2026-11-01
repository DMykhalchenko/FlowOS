// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7436 / DEC-258 — the name in the history was replaced at the person's request.
public sealed record StudioInstructorAnonymised(
    TenantId TenantId,
    StudioInstructorId InstructorId,
    DateTimeOffset OccurredAtUtc);
