// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Whether an actor is a Host of the studio — asked by Relationships to decide who may dismiss a recommendation
/// addressed to a studio. Owner decision (#6771): ANY host may, and the dismissal applies to the studio as a whole.
/// The recommendation is platform-scoped and carries no tenant, so the answer cannot come from the aggregate.
/// Implemented where host membership lives (#6776).
/// </summary>
public interface IStudioHostProbe
{
    Task<bool> IsHostAsync(PlatformActorId actor, TenantId studio, CancellationToken cancellationToken);
}
