// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerCalendarSyncRecordRepository : IPractitionerCalendarSyncRecordRepository
{
    private readonly PractitionerDbContext _db;

    public PractitionerCalendarSyncRecordRepository(PractitionerDbContext db) => _db = db;

    public Task<PractitionerCalendarSyncRecord?> FindAsync(
        PractitionerIntegrationId practitionerIntegrationId, TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken)
        => _db.PractitionerCalendarSyncRecords.FirstOrDefaultAsync(
            r => r.PractitionerIntegrationId == practitionerIntegrationId && r.TenantId == tenantId && r.SessionId == sessionId,
            cancellationToken);

    public Task<PractitionerCalendarSyncRecord?> FindByTenantAndSessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken)
        => _db.PractitionerCalendarSyncRecords.FirstOrDefaultAsync(
            r => r.TenantId == tenantId && r.SessionId == sessionId, cancellationToken);

    public Task AddAsync(PractitionerCalendarSyncRecord record, CancellationToken cancellationToken)
    {
        _db.PractitionerCalendarSyncRecords.Add(record);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
