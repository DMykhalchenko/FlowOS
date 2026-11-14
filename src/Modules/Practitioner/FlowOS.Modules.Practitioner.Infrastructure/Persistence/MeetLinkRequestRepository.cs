// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class MeetLinkRequestRepository : IMeetLinkRequestRepository
{
    private readonly PractitionerDbContext _db;

    public MeetLinkRequestRepository(PractitionerDbContext db) => _db = db;

    public Task<MeetLinkRequest?> FindBySessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken)
        => _db.MeetLinkRequests.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.SessionId == sessionId, cancellationToken);

    public async Task<IReadOnlyList<MeetLinkRequest>> GetPendingAsync(int limit, CancellationToken cancellationToken)
        => await _db.MeetLinkRequests
            .Where(r => r.State == MeetLinkRequestState.Pending)
            .OrderBy(r => r.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(MeetLinkRequest request, CancellationToken cancellationToken)
    {
        _db.MeetLinkRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(MeetLinkRequest request, CancellationToken cancellationToken)
    {
        _db.MeetLinkRequests.Remove(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
