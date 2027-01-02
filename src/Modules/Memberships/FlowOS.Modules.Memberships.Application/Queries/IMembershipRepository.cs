// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipRepository
{
    Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken cancellationToken);
    // DEC-459 — the studio's membership that drew the visit for this attendance (one attendance draws at most one), and which of these drew at all.
    Task<Membership?> FindByDrawnAttendanceAsync(TenantId tenantId, Guid attendanceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken cancellationToken);
    // DEC-451 — the shared memberships this client is a member of. GetByClientAsync stays the owner's list; a caller that asks what
    // the client can draw from reads both.
    Task<IReadOnlyList<Membership>> GetSharedWithClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken);

    // The «Абонементи» cell's window (#2529): every membership of the tenant whose validity ENDS in
    // [from, to], any status. ValidUntil is the axis — the cell answers "what is running out, and when" —
    // so status must not be filtered: it places the row, it does not select it.
    Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #7332 — the candidates for the «закінчується» rule: Active, tenant-scoped, not past their last day, and either
    // ending by `endsOnOrBefore` or count-based with at most `maxRemainingVisits` left. A coarse SQL cut; the
    // aggregate (Membership.IsExpiringOn) is the rule, so a caller re-asks it rather than trusting this filter.
    Task<IReadOnlyList<Membership>> GetExpiringCandidatesAsync(TenantId tenantId, DateTimeOffset notBefore, DateTimeOffset endsOnOrBefore, int maxRemainingVisits, CancellationToken cancellationToken);

    // One round trip for a whole page of clients (#7058): the «Люди» list needs each row's membership and a
    // per-row GetByClientAsync would be an N+1. Tenant-scoped like every other read here.
    Task<IReadOnlyList<Membership>> GetByClientsAsync(TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken);

    // #10946 — «N активних» of the kinds list: how many of the tenant's memberships issued or bought from each kind are Active and not past their last day (`notBefore` is the studio's today as a day label).
    // Memberships with no source kind are not counted; a kind with none is absent from the result.
    Task<IReadOnlyDictionary<Guid, int>> CountActiveBySourcePlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken);

    Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken);

    // Cross-tenant by design (#2017) — a student's own memberships span studios; the relationship
    // graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033). Self-service only:
    // scoped by the caller's own ClientIds, never used for cross-tenant listing of OTHER clients.
    //
    // #3961 — a SET, not one id. A MembershipClientId is a CRM ClientId, and CRM mints a separate
    // Client per tenant for the same person (Client.CreateLinked → ClientId.New()). So "this student's
    // memberships across studios" is a query over every client row linked to their platform actor, not
    // over one id: a singular parameter can only ever answer for one studio, while its name promises all.
    Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken);

    // DEC-451 — the memberships any of these client cards shares without owning, in whichever space.
    Task<IReadOnlyList<Membership>> GetSharedAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken);
    // Makes the next save check the membership's row version even when only its members changed.
    void TouchForConcurrency(Membership membership);
    Task AddAsync(Membership membership, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
