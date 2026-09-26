// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Whether an actor is a practitioner, i.e. holds a practitioner profile — asked by Relationships before it
/// addresses a session-interest request to someone (#6232, TRC-INTEREST-001). Relationships depends only on
/// BuildingBlocks and must not reference the Practitioner module, so the question crosses the boundary as
/// this contract, the same shape as <see cref="IPractitionerProfileConflictProbe"/> but for a different
/// caller and purpose. Implemented in <c>FlowOS.Modules.Practitioner.Infrastructure</c>.
/// </summary>
public interface IPractitionerExistenceProbe
{
    Task<bool> IsPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
