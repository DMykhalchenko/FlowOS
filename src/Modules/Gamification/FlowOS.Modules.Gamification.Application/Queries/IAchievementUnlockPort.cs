// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

/// <summary>
/// Port that allows other modules to trigger achievement unlocks without
/// depending on the Gamification module directly.
/// </summary>
public interface IAchievementUnlockPort
{
    Task TryUnlockAsync(TenantId tenantId, Guid clientId, AchievementType type, string triggerRef, CancellationToken cancellationToken);
}
