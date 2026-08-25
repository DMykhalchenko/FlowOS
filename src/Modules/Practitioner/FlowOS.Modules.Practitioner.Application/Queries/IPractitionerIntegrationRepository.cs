// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerIntegrationRepository
{
    Task<PractitionerIntegration?> FindAsync(
        PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken cancellationToken);

    // #4417 — the GDPR-erasure sweep's entry point: every record for the actor, across every provider,
    // not just the one Revoke happens to be called for. FindAsync alone cannot express "all of them"
    // without the caller already knowing which providers exist.
    Task<IReadOnlyList<PractitionerIntegration>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(PractitionerIntegration integration, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
