using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Shop.Domain;

file sealed class FakeProductRepository : IProductRepository
{
    private readonly List<Product> _store = [];
    public Task<Product?> FindAsync(ProductId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<IReadOnlyList<Product>> GetAllByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Product>>(_store.Where(p => p.TenantId == tenantId).OrderBy(p => p.Name).ToList());

    public Task<IReadOnlyList<Product>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Product>>(_store.Where(p => p.TenantId == tenantId).Skip(skip).Take(take).ToList());
    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId));
    public Task<int> CountAvailableByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId && p.IsAvailable));
    public Task AddAsync(Product p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class ProductImageTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MediaRef Image = MediaRef.From("t.deadbeef.cafef00d");

    private static Product NewProduct() => Product.Create(Tenant, "Mat", "Equipment", 50000, 10);

    [Fact]
    public void SetImage_StoresTheReference()
    {
        var product = NewProduct();
        product.SetImage(Image);
        Assert.Equal(Image, product.Image);
    }

    [Fact]
    public void ClearImage_RemovesTheReference()
    {
        var product = NewProduct();
        product.SetImage(Image);
        product.ClearImage();
        Assert.Null(product.Image);
    }

    [Fact]
    public void SetImage_RejectsEmptyReference()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => NewProduct().SetImage(default));
        Assert.Equal("shop.product_image_invalid", ex.Message);
    }

    [Fact]
    public async Task SetProductImageHandler_SetsImageAndReturnsRef()
    {
        var repo = new FakeProductRepository();
        var product = NewProduct();
        await repo.AddAsync(product, CancellationToken.None);

        var dto = await new SetProductImageHandler(repo)
            .HandleAsync(new SetProductImageCommand(Tenant, product.Id, Image), CancellationToken.None);

        Assert.Equal(Image.Key, dto.ImageRef);
        Assert.Equal(Image, product.Image);
    }

    [Fact]
    public async Task SetProductImageHandler_RejectsCrossTenantProduct()
    {
        var repo = new FakeProductRepository();
        var product = NewProduct();
        await repo.AddAsync(product, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new SetProductImageHandler(repo)
            .HandleAsync(new SetProductImageCommand(TenantId.New(), product.Id, Image), CancellationToken.None));
        Assert.Equal("shop.product_not_found", ex.Message);
    }

    [Fact]
    public async Task ClearProductImageHandler_ClearsTheReference()
    {
        var repo = new FakeProductRepository();
        var product = NewProduct();
        product.SetImage(Image);
        await repo.AddAsync(product, CancellationToken.None);

        var dto = await new ClearProductImageHandler(repo)
            .HandleAsync(new ClearProductImageCommand(Tenant, product.Id), CancellationToken.None);

        Assert.Null(dto.ImageRef);
        Assert.Null(product.Image);
    }
}
