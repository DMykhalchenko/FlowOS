using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class OrderRepository : IOrderRepository
{
    private readonly PaymentsDbContext _db;
    public OrderRepository(PaymentsDbContext db) => _db = db;

    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

    // The subject list is a PostgreSQL text[] mapped from the aggregate's private backing field, so the
    // match is `<value> = ANY(subject_refs)` and is served by the GIN index on that column. Addressed
    // through EF.Property because the aggregate exposes the list read-only and EF maps the field.
    public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken cancellationToken)
        => _db.Orders.FirstOrDefaultAsync(
            o => o.TenantId == tenantId && EF.Property<List<string>>(o, "_subjectRefs").Contains(subjectRef),
            cancellationToken);

    public async Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Orders
            .Where(o => o.TenantId == tenantId && o.CreatedAt >= from && o.CreatedAt <= to)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(Order order, CancellationToken cancellationToken)
    {
        _db.Orders.Add(order);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
