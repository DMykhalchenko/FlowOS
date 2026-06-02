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

    public Task<IReadOnlyList<Product>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
        => _db.Products.Where(p => p.TenantId == tenantId).ToListAsync(ct)
              .ContinueWith(t => (IReadOnlyList<Product>)t.Result, TaskScheduler.Default);

    public Task AddAsync(Product product, CancellationToken ct) { _db.Products.Add(product); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}
