// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerCalendarSyncRecordRepository
{
    // (PractitionerIntegrationId, TenantId, SessionId) is the unique key the #4432 migration enforces —
    // a practitioner's single personal calendar sees one row per (their integration, tenant, session)
    // triple, which is what makes cross-studio aggregation onto that one calendar automatic rather than
    // a piece of logic this repository or its callers have to implement.
    Task<PractitionerCalendarSyncRecord?> FindAsync(
        PractitionerIntegrationId practitionerIntegrationId, TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken);

    // ClassCancelled carries no instructor/actor info at all (see SlotInstructorAssigned vs. ClassCancelled
    // in Scheduling.Domain.Events) — so the delete path cannot resolve a PractitionerIntegrationId the way
    // insert does, and looks the record up by (TenantId, SessionId) alone instead. Safe because a session
    // has at most one assigned instructor, hence at most one PractitionerCalendarSyncRecord.
    Task<PractitionerCalendarSyncRecord?> FindByTenantAndSessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken);

    Task AddAsync(PractitionerCalendarSyncRecord record, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
