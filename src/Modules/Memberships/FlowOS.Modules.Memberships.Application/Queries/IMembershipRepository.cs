using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipRepository
{
    Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken cancellationToken);
    Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken);
    Task AddAsync(Membership membership, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
