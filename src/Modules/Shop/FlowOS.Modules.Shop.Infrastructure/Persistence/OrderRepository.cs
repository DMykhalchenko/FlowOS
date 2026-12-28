// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Shop.Infrastructure.Persistence;

public sealed class OrderRepository : IOrderRepository
{
    private readonly ShopDbContext _db;
    public OrderRepository(ShopDbContext db) => _db = db;

    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
        => _db.Orders.Include(o => o.LineItems).FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);

    public async Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct)
        => await _db.Orders.Include(o => o.LineItems).Where(o => o.TenantId == tenantId).OrderBy(o => o.Id).Skip(skip).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<Order>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => await _db.Orders
            .Include(o => o.LineItems)
            .Where(o => o.TenantId == tenantId && o.PlacedAt >= from && o.PlacedAt <= to)
            .OrderByDescending(o => o.PlacedAt)
            .ThenBy(o => o.Id) // #11449
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Order>> GetByClientAsync(TenantId tenantId, ShopClientId clientId, CancellationToken ct)
        => await _db.Orders.Include(o => o.LineItems).Where(o => o.TenantId == tenantId && o.ClientId == clientId).ToListAsync(ct);

    public async Task<IReadOnlyList<Order>> GetPendingPlacedBeforeAsync(DateTimeOffset cutoff, int skip, int take, CancellationToken ct)
        => await _db.Orders
            .Where(o => o.Status == OrderStatus.Pending && o.PlacedAt < cutoff)
            .OrderBy(o => o.PlacedAt)
            .ThenBy(o => o.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct)
        => _db.Orders.CountAsync(o => o.TenantId == tenantId, ct);

    public Task AddAsync(Order order, CancellationToken ct) { _db.Orders.Add(order); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => ShopSave.SaveAsync(_db, ct);
}
