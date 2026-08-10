using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipPurchaseRepository
{
    Task<MembershipPurchase?> FindAsync(MembershipPurchaseId id, TenantId tenantId, CancellationToken cancellationToken);

    Task AddAsync(MembershipPurchase purchase, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
