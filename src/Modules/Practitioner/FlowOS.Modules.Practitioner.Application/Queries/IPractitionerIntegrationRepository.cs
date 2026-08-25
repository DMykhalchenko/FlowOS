// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerIntegrationRepository
{
    Task<PractitionerIntegration?> FindAsync(
        PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken cancellationToken);

    Task AddAsync(PractitionerIntegration integration, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
