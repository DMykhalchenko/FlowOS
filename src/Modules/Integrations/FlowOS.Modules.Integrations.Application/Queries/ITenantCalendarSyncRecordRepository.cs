// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface ITenantCalendarSyncRecordRepository
{
    // (TenantId, SessionId) is the unique key #4408's migration enforces at the database level.
    Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken);

    Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
