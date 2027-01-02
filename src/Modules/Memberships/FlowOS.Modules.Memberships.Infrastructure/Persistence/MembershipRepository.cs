// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipRepository : IMembershipRepository
{
    private const string ConsumedVisitAttendanceIndex = "ux_membership_consumed_visits_attendance";

    private readonly MembershipsDbContext _db;
    public MembershipRepository(MembershipsDbContext db) => _db = db;

    // #13886 — one query with joins for the members and the taken visits, as EF already did when nobody said (it warned about that).
    private IQueryable<Membership> Aggregates => _db.Memberships.AsSingleQuery();

    public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken cancellationToken)
        => Aggregates.FirstOrDefaultAsync(m => m.Id == id && m.TenantId == tenantId, cancellationToken);

    public Task<Membership?> FindByDrawnAttendanceAsync(TenantId tenantId, Guid attendanceId, CancellationToken cancellationToken)
        => Aggregates.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.ConsumedVisits.Any(v => v.AttendanceId == attendanceId), cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken)
        => await _db.Memberships
            .Where(m => m.TenantId == tenantId)
            .SelectMany(m => m.ConsumedVisits)
            .Where(v => attendanceIds.Contains(v.AttendanceId))
            .Select(v => v.AttendanceId)
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken cancellationToken)
        => await Aggregates.Where(m => m.TenantId == tenantId && m.ClientId == clientId).OrderBy(m => m.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetSharedWithClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken)
        => await Aggregates
            .Where(m => m.TenantId == tenantId && m.Members.Any(x => x.ClientId == clientId))
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await Aggregates
            .Include(m => m.ConsumedVisits)
            // #12718 — an Active membership that ends AFTER the window (an unlimited one runs for decades) is still issued and still running; the window selects what ends in it, not which memberships exist.
            .Where(m => m.TenantId == tenantId && m.ValidUntil >= from && (m.ValidUntil <= to || m.Status == MembershipStatus.Active))
            .OrderBy(m => m.ValidUntil)
            .ThenBy(m => m.Id) // #11449 — many memberships share one expiry day
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountActiveBySourcePlanAsync(
        TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken)
        => await Aggregates
            .Where(m => m.TenantId == tenantId && m.SourcePlanId != null && m.Status == MembershipStatus.Active && m.ValidUntil >= notBefore)
            .GroupBy(m => m.SourcePlanId!.Value)
            .Select(g => new { PlanId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PlanId, x => x.Count, cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetExpiringCandidatesAsync(
        TenantId tenantId, DateTimeOffset notBefore, DateTimeOffset endsOnOrBefore, int maxRemainingVisits, CancellationToken cancellationToken)
        => await Aggregates
            .Where(m => m.TenantId == tenantId
                && m.Status == MembershipStatus.Active
                && m.ValidUntil >= notBefore
                && (m.ValidUntil <= endsOnOrBefore || (!m.IsUnlimited && m.RemainingVisits <= maxRemainingVisits)))
            .OrderBy(m => m.ValidUntil)
            .ThenBy(m => m.Id) // #11449 — many memberships share one expiry day
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetByClientsAsync(TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken)
        => clientIds.Count == 0
            ? []
            : await Aggregates.Where(m => m.TenantId == tenantId && clientIds.Contains(m.ClientId)).ToListAsync(cancellationToken);

    public Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken)
        => Aggregates.CountAsync(m => m.TenantId == tenantId && m.ClientId == clientId, cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken)
        => clientIds.Count == 0
            ? []
            : await Aggregates.Where(m => clientIds.Contains(m.ClientId)).OrderBy(m => m.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetSharedAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken)
        => clientIds.Count == 0
            ? []
            : await Aggregates.Where(m => m.Members.Any(x => clientIds.Contains(x.ClientId))).OrderBy(m => m.Id).ToListAsync(cancellationToken);

    public void TouchForConcurrency(Membership membership) => _db.Entry(membership).Property(m => m.Status).IsModified = true;

    public Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        _db.Memberships.Add(membership);
        return Task.CompletedTask;
    }

    // ADR-0029 — the loser of a race on one membership row is refused by its row version; the tracker is cleared so the retry
    // reloads the winner's state instead of finding the stale instance it already tracks.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException(MembershipConflict.Code);
        }
        // #8679 — the SAME attendance drawn by two writers at once: the loser's insert of the consumed visit meets the winner's row before its
        // own version check runs, so it surfaces as the unique index's 23505. It is the same lost race: the retry finds the draw already there
        // and answers idempotently, instead of a raw DbUpdateException reaching the caller.
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation, ConstraintName: ConsumedVisitAttendanceIndex })
        {
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException(MembershipConflict.Code);
        }
    }
}
