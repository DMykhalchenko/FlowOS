// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class LeasedHostGrantRepository : ILeasedHostGrantRepository
{
    private readonly SchedulingDbContext _db;

    public LeasedHostGrantRepository(SchedulingDbContext db) => _db = db;

    // #4653 — the window is filtered HERE, in SQL. It used to materialise an actor's entire lease history
    // at a venue and filter it in C#: correct, but unbounded — a grant row is never deleted (#4652 keeps an
    // ended one as a tombstone, and a lease that merely reaches EffectiveToUtc is left alone by design,
    // DEC-098), so the set this returned could only grow, forever, on a path taken by every slot creation
    // and every rent raise.
    //
    // The three terms mirror the first three of LeasedHostGrant.AuthorisesAt exactly. The fourth — the hall
    // — is deliberately left to it: `HallId is null` means every hall the studio holds, and expressing that
    // twice is how the two copies drift. So this returns a superset and AuthorisesAt still decides.
    public async Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
        TenantId tenantId, PlatformActorId granteeActorId, DateTimeOffset asOfUtc, CancellationToken cancellationToken)
        => await _db.LeasedHostGrants
            .Where(g => g.TenantId == tenantId
                     && g.GranteeActorId == granteeActorId
                     && g.EndedAtUtc == null
                     && g.EffectiveFromUtc <= asOfUtc
                     && asOfUtc < g.EffectiveToUtc)
            .OrderBy(g => g.EffectiveFromUtc).ThenBy(g => g.HostLeaseId) // #11449
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LeasedHostGrant>> ListForHallAsync(
        TenantId tenantId, HallId hallId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => await _db.LeasedHostGrants
            .Where(g => g.TenantId == tenantId
                     && g.HallId == hallId
                     && g.EndedAtUtc == null
                     && g.EffectiveFromUtc < toUtc
                     && fromUtc < g.EffectiveToUtc)
            .OrderBy(g => g.EffectiveFromUtc).ThenBy(g => g.HostLeaseId) // #11449
            .ToListAsync(cancellationToken);

    // #4652 — DbSet.FindAsync, not FirstOrDefaultAsync: it consults the CHANGE TRACKER before the
    // database. Both projection handlers share one DbContext for the whole drain, so an activation that
    // was Added and then failed to save leaves its row tracked-but-uncommitted; a query-only lookup does
    // not see it, and the ending behind it would Add a second row under the same key and fail on the
    // duplicate — taking itself down along with the activation it was supposed to overrule.
    public async Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
        => await _db.LeasedHostGrants.FindAsync([hostLeaseId], cancellationToken);

    public async Task<bool> TryAddAsync(LeasedHostGrant grant, CancellationToken cancellationToken)
    {
        _db.LeasedHostGrants.Add(grant);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // The context is shared by both projection handlers for the whole drain, so the entity that lost must
            // not stay tracked as Added: the next SaveChanges would try to insert it again and fail the handler
            // behind this one for a reason that is not its own.
            _db.Entry(grant).State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
