// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7436 / DEC-258 — an instructor's name or phone was edited (the phone itself is not carried: the event stream holds no second copy of it).
public sealed record StudioInstructorUpdated(
    TenantId TenantId,
    StudioInstructorId InstructorId,
    DateTimeOffset OccurredAtUtc);
