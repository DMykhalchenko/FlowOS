using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipRepository
{
    Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken cancellationToken);
    // The «Абонементи» cell's window (#2529): every membership of the tenant whose validity ENDS in
    // [from, to], any status. ValidUntil is the axis — the cell answers "what is running out, and when" —
    // so status must not be filtered: it places the row, it does not select it.
    Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken);

    // Cross-tenant by design (#2017) — a student's own memberships span studios; the relationship
    // graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033). Self-service only:
    // scoped by the caller's own ClientId, never used for cross-tenant listing of OTHER clients.
    Task<IReadOnlyList<Membership>> GetByClientAcrossTenantsAsync(MembershipClientId clientId, CancellationToken cancellationToken);

    Task AddAsync(Membership membership, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
