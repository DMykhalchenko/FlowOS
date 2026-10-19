// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-248 item 4 (D20-R4) — the PlanOwner pattern (DEC-146): an opaque (Kind, Guid), never a foreign key. A
// Practitioner owner is a platform actor with no tenant (DEC-011). Defined here rather than shared with
// LearningPaths' PlanOwner for the reason PlanOwner gives: a cross-module reference would break the
// boundary the architecture tests enforce.
public readonly record struct RewardOwner(RewardOwnerKind Kind, Guid Id)
{
    public static RewardOwner Studio(TenantId tenantId) => new(RewardOwnerKind.Studio, tenantId.Value);

    public static RewardOwner Practitioner(PlatformActorId actorId) => new(RewardOwnerKind.Practitioner, actorId.Value);

    // Guid.Empty is what default(RewardOwner) reads as. Reward.Create refuses it.
    public bool IsUnowned => Id == Guid.Empty;

    // The tenant of a reward is derived from its owner, never passed beside it: present iff the owner is
    // a studio, and then equal to it.
    public TenantId? TenantId => Kind == RewardOwnerKind.Studio ? new TenantId(Id) : null;
}
