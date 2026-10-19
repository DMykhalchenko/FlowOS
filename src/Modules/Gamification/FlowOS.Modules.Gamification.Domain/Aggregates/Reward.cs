// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// A redeemable reward priced in points, defined by a studio or by a teacher with no studio (DEC-248 item 4).
/// The tenant is derived from the owner — present iff the owner is a studio — so it is never passed beside it.
/// </summary>
public sealed class Reward : INullableTenantOwned
{
    public RewardId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public RewardOwnerKind OwnerKind { get; private set; }
    public Guid OwnerId { get; private set; }
    public RewardOwner Owner => new(OwnerKind, OwnerId);
    public string Name { get; private set; } = string.Empty;
    public int PointCost { get; private set; }
    public bool IsActive { get; private set; }

    // Required by EF Core for materialization.
    private Reward() { }

    private Reward(RewardId id, RewardOwner owner, string name, int pointCost)
    {
        Id = id; OwnerKind = owner.Kind; OwnerId = owner.Id; TenantId = owner.TenantId;
        Name = name; PointCost = pointCost; IsActive = true;
    }

    public static Reward Create(RewardOwner owner, string name, int pointCost)
    {
        if (owner.IsUnowned)
            throw new InvalidOperationException("gamification.reward_owner_required");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (pointCost < 0)
            throw new InvalidOperationException("gamification.reward_cost_invalid");

        return new Reward(RewardId.New(), owner, name.Trim(), pointCost);
    }

    public void Deactivate() => IsActive = false;

    // DEC-137 §4 — the orchestrated account merge re-points a retired teacher's rewards at the survivor. A
    // studio's reward is never moved: its owner id is a tenant, and a tenant may share the actor's Guid (ADR-0019).
    public bool MoveOwnerOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (OwnerKind != RewardOwnerKind.Practitioner || OwnerId != retired.Value)
            return false;

        OwnerId = survivor.Value;
        return true;
    }

    /// <summary>Guards that this reward may be granted; throws a typed domain error otherwise.</summary>
    public void EnsureAvailable()
    {
        if (!IsActive)
            throw new InvalidOperationException("gamification.reward_not_available");
    }
}
