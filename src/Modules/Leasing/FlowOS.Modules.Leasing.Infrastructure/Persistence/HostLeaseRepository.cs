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
            .ThenBy(l => l.Id) // #11449 — the feed leans on this order between its own band keys
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HostLease>> ListForStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.HostLeases
            .Where(l => l.TenantId == tenantId)
            .OrderByDescending(l => l.ProposedAt)
            .ThenBy(l => l.Id) // #11449 — the feed leans on this order between its own band keys
            .ToListAsync(cancellationToken);

    public Task AddAsync(HostLease lease, CancellationToken cancellationToken)
    {
        _db.HostLeases.Add(lease);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
