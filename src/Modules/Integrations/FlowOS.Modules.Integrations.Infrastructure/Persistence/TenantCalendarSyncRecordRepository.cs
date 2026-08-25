// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class TenantCalendarSyncRecordRepository : ITenantCalendarSyncRecordRepository
{
    private readonly IntegrationsDbContext _db;

    public TenantCalendarSyncRecordRepository(IntegrationsDbContext db) => _db = db;

    public Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken)
        => _db.TenantCalendarSyncRecords
              .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.SessionId == sessionId, cancellationToken);

    public Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken)
    {
        _db.TenantCalendarSyncRecords.Add(record);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
