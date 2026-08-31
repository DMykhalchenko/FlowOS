// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #4750 — the scoped exception to DEC #3335's no-delete stance: an unlinked, unreferenced
// placeholder row was removed from the roster.
public sealed record StudioInstructorDeleted(
    TenantId TenantId,
    StudioInstructorId InstructorId,
    DateTimeOffset OccurredAtUtc);
