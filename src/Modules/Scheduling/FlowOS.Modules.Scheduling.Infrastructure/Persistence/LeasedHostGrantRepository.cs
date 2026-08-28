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

    // #4652 — DbSet.FindAsync, not FirstOrDefaultAsync: it consults the CHANGE TRACKER before the
    // database. Both projection handlers share one DbContext for the whole drain, so an activation that
    // was Added and then failed to save leaves its row tracked-but-uncommitted; a query-only lookup does
    // not see it, and the ending behind it would Add a second row under the same key and fail on the
    // duplicate — taking itself down along with the activation it was supposed to overrule.
    public async Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
        => await _db.LeasedHostGrants.FindAsync([hostLeaseId], cancellationToken);

    public void Add(LeasedHostGrant grant) => _db.LeasedHostGrants.Add(grant);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
