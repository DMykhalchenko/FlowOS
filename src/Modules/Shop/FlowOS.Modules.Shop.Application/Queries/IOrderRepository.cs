using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Queries;

public interface IOrderRepository
{
    Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);
    Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(Order order, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
