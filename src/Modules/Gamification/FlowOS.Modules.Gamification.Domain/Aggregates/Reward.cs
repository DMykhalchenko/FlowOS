// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>A tenant-defined redeemable reward priced in points.</summary>
public sealed class Reward : ITenantOwned
{
    public RewardId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int PointCost { get; private set; }
    public bool IsActive { get; private set; }

    // Required by EF Core for materialization.
    private Reward() { }

    private Reward(RewardId id, TenantId tenantId, string name, int pointCost)
    {
        Id = id; TenantId = tenantId; Name = name; PointCost = pointCost; IsActive = true;
    }

    public static Reward Create(TenantId tenantId, string name, int pointCost)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (pointCost < 0)
            throw new InvalidOperationException("gamification.reward_cost_invalid");

        return new Reward(RewardId.New(), tenantId, name.Trim(), pointCost);
    }

    public void Deactivate() => IsActive = false;

    /// <summary>Guards that this reward may be granted; throws a typed domain error otherwise.</summary>
    public void EnsureAvailable()
    {
        if (!IsActive)
            throw new InvalidOperationException("gamification.reward_not_available");
    }
}
