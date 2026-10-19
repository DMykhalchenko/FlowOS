// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Wires IAchievementUnlockPort (from any module) to the Gamification module's UnlockAchievementHandler.
/// Lives in the web host — the only layer that may reference both sides.
/// </summary>
internal sealed class AchievementUnlockAdapter : IAchievementUnlockPort
{
    private readonly UnlockAchievementHandler _handler;
    public AchievementUnlockAdapter(UnlockAchievementHandler handler) => _handler = handler;

    public Task TryUnlockAsync(TenantId tenantId, Guid clientId, AchievementType type, string triggerRef, CancellationToken cancellationToken)
        => _handler.HandleAsync(
            new UnlockAchievementCommand(tenantId, GamificationSubject.OfClient(clientId), type, triggerRef),
            cancellationToken);
}
