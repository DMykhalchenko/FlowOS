// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class TenantCalendarSyncRecordRepository : ITenantCalendarSyncRecordRepository
{
    private readonly IntegrationsDbContext _db;

    public TenantCalendarSyncRecordRepository(IntegrationsDbContext db) => _db = db;

    public Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken)
        => _db.TenantCalendarSyncRecords
              .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.SessionId == sessionId, cancellationToken);

    public async Task<IReadOnlyList<TenantCalendarSyncRecord>> ListActiveByTenantIntegrationAsync(
        TenantIntegrationId tenantIntegrationId, CancellationToken cancellationToken)
        => await _db.TenantCalendarSyncRecords
              .Where(r => r.TenantIntegrationId == tenantIntegrationId && r.State != CalendarSyncState.Deleted)
              .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TenantCalendarSyncRecord>> GetRetryEligibleAsync(
        DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.TenantCalendarSyncRecords
              .Where(r => r.State == CalendarSyncState.Failed && r.NextRetryAtUtc != null && r.NextRetryAtUtc <= now)
              .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken)
    {
        _db.TenantCalendarSyncRecords.Add(record);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
