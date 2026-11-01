// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7436 / DEC-258 — the instructor left the lists and the choice of a leader; the phone was deleted.
public sealed record StudioInstructorArchived(
    TenantId TenantId,
    StudioInstructorId InstructorId,
    DateTimeOffset OccurredAtUtc);
