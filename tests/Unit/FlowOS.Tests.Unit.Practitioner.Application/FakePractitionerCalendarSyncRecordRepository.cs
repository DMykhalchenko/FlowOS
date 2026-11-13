// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerCalendarSyncRecordRepository : IPractitionerCalendarSyncRecordRepository
{
    private readonly List<PractitionerCalendarSyncRecord> _store = [];
    public bool SaveChangesCalled { get; private set; }
    public int AddCallCount { get; private set; }

    public IReadOnlyList<PractitionerCalendarSyncRecord> All => _store;

    public Task<PractitionerCalendarSyncRecord?> FindAsync(
        PractitionerIntegrationId practitionerIntegrationId, TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(
            r => r.PractitionerIntegrationId == practitionerIntegrationId && r.TenantId == tenantId && r.SessionId == sessionId));

    public Task<PractitionerCalendarSyncRecord?> FindByTenantAndSessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(r => r.TenantId == tenantId && r.SessionId == sessionId));

    public Task AddAsync(PractitionerCalendarSyncRecord record, CancellationToken cancellationToken)
    {
        _store.Add(record);
        AddCallCount++;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
