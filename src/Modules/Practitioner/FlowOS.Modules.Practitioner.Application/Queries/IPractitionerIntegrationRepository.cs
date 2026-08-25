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

    // #4432 — revoke (practitioner-initiated or the GDPR-erasure sweep) must leave zero orphaned rows
    // in the integration's calendar sync bookkeeping. Deletes immediately (not tracked/deferred to
    // SaveChangesAsync) so it succeeds independently of whatever else the caller's unit of work does.
    Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
