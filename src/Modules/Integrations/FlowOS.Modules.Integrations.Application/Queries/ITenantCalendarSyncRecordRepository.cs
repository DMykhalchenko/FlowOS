// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface ITenantCalendarSyncRecordRepository
{
    // (TenantId, SessionId) is the unique key #4408's migration enforces at the database level.
    Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken);

    // #4461 — every non-Deleted record for one TenantIntegration, so a disable can clear their
    // GoogleEventId references locally without a second round-trip to Google.
    Task<IReadOnlyList<TenantCalendarSyncRecord>> ListActiveByTenantIntegrationAsync(
        TenantIntegrationId tenantIntegrationId, CancellationToken cancellationToken);

    Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
