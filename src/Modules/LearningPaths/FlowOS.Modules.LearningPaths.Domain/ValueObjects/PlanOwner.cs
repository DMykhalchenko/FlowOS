// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

// DEC-146 (item 5 is DEC-154's) — an opaque (Kind, Guid), never a foreign key: a Practitioner owner is a platform actor with
// no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)). Defined locally rather than shared with Scheduling's SlotOwner for the reason
// SlotOwner gives: a cross-module project reference would break the boundary the architecture tests
// enforce. Immutable for the plan's life — ownership is never transferred (DEC-146 rule 3).
public readonly record struct PlanOwner(PlanOwnerKind Kind, Guid Id)
{
    public static PlanOwner Studio(TenantId tenantId) => new(PlanOwnerKind.Studio, tenantId.Value);

    public static PlanOwner Practitioner(PlatformActorId actorId) => new(PlanOwnerKind.Practitioner, actorId.Value);

    // Guid.Empty is what default(PlanOwner) reads as. LearningPath.Create refuses it.
    public bool IsUnowned => Id == Guid.Empty;

    // The tenant a plan belongs to is derived from its owner, never passed beside it: present iff the
    // owner is a studio, and then equal to it.
    public TenantId? TenantId => Kind == PlanOwnerKind.Studio ? new TenantId(Id) : null;
}
