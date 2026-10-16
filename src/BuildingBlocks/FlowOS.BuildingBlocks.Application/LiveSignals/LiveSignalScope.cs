// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.LiveSignals;

// Who a signal is for: a person, or a studio's host screens (D22-L2). Equality is by kind AND id, so an actor id
// and a tenant id that happen to be equal never cross.
public readonly record struct LiveSignalScope(LiveSignalScopeKind Kind, Guid Id)
{
    public static LiveSignalScope ForActor(PlatformActorId actor) => new(LiveSignalScopeKind.Actor, actor.Value);

    public static LiveSignalScope ForTenant(TenantId tenant) => new(LiveSignalScopeKind.Tenant, tenant.Value);
}
