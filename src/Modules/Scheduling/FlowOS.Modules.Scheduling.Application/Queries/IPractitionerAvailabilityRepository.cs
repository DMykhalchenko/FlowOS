// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IPractitionerAvailabilityRepository
{
    // Actor-scoped (IPlatformOwned) — one row per practitioner, not per tenant. Null when the practitioner
    // has never had a range recorded.
    Task<PractitionerAvailability?> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    void Add(PractitionerAvailability availability);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
