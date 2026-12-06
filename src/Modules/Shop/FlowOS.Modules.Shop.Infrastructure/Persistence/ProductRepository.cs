// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Shop.Infrastructure.Persistence;

public sealed class ProductRepository : IProductRepository
{
    private readonly ShopDbContext _db;
    public ProductRepository(ShopDbContext db) => _db = db;

    public Task<Product?> FindAsync(ProductId id, TenantId tenantId, CancellationToken ct)
        => _db.Products.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, ct);

    public async Task<IReadOnlyList<Product>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct)
        => await // #11449 — by the name the picker shows, the id last: the order was the id, a Guid, and the picker keeps only the first 50.
        _db.Products.Where(p => p.TenantId == tenantId).OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(skip).Take(take).ToListAsync(ct);

    public async Task<IReadOnlyList<Product>> GetAllByTenantAsync(TenantId tenantId, CancellationToken ct)
        => await _db.Products.Where(p => p.TenantId == tenantId).OrderBy(p => p.Name).ThenBy(p => p.Id).ToListAsync(ct);

    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct)
        => _db.Products.CountAsync(p => p.TenantId == tenantId, ct);

    public Task<int> CountAvailableByTenantAsync(TenantId tenantId, CancellationToken ct)
        => _db.Products.CountAsync(p => p.TenantId == tenantId && p.IsAvailable, ct);

    public Task AddAsync(Product product, CancellationToken ct) { _db.Products.Add(product); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => ShopSave.SaveAsync(_db, ct);
}
