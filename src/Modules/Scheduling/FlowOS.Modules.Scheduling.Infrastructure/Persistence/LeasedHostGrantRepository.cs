// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class LeasedHostGrantRepository : ILeasedHostGrantRepository
{
    private readonly SchedulingDbContext _db;

    public LeasedHostGrantRepository(SchedulingDbContext db) => _db = db;

    public async Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
        TenantId tenantId, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        => await _db.LeasedHostGrants
            .Where(g => g.TenantId == tenantId && g.GranteeActorId == granteeActorId)
            .ToListAsync(cancellationToken);

    public Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
        => _db.LeasedHostGrants.FirstOrDefaultAsync(g => g.HostLeaseId == hostLeaseId, cancellationToken);

    public void Add(LeasedHostGrant grant) => _db.LeasedHostGrants.Add(grant);

    public void Remove(LeasedHostGrant grant) => _db.LeasedHostGrants.Remove(grant);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
