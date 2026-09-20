// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HostLeaseRepository : IHostLeaseRepository
{
    private readonly LeasingDbContext _db;

    public HostLeaseRepository(LeasingDbContext db) => _db = db;

    public Task<HostLease?> FindAsync(TenantId tenantId, HostLeaseId id, CancellationToken cancellationToken)
        => _db.HostLeases.FirstOrDefaultAsync(l => l.Id == id && l.TenantId == tenantId, cancellationToken);

    // Deliberately NOT tenant-filtered: the grantee is outside every tenant that offers them space.
    public async Task<IReadOnlyList<HostLease>> ListForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
        => await _db.HostLeases
            .Where(l => l.GranteeActorId == granteeActorId)
            .OrderByDescending(l => l.ProposedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HostLease>> ListForStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.HostLeases
            .Where(l => l.TenantId == tenantId)
            .OrderByDescending(l => l.ProposedAt)
            .ToListAsync(cancellationToken);

    public Task<int> CountProposedForStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.HostLeases
            .CountAsync(l => l.TenantId == tenantId && l.Status == HostLeaseStatus.Proposed, cancellationToken);

    // Not tenant-filtered either, and for the same reason ListForGranteeAsync is not: the practitioner
    // this counts for may hold offers from three venues and a tenant of their own from none of them.
    public Task<int> CountProposedForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
        => _db.HostLeases
            .CountAsync(l => l.GranteeActorId == granteeActorId && l.Status == HostLeaseStatus.Proposed, cancellationToken);

    public Task AddAsync(HostLease lease, CancellationToken cancellationToken)
    {
        _db.HostLeases.Add(lease);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
