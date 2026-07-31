using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IOrderRepository
{
    Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken cancellationToken);

    // The order that stands — or once stood — for this subject. Tenant-scoped like every other read here;
    // the subject reference is opaque to Payments, so this is a string match and nothing more.
    Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken);

    // #3478 — the orders opened inside a window, for the money view that must show what is OWED and not
    // only what was received. Returned whole (settled ones included) because outstanding-ness is DERIVED
    // from the order's settlements (ADR-0017: paid-state is never stored), so it cannot be a WHERE clause
    // here without the ledger to compare against.
    Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task AddAsync(Order order, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
