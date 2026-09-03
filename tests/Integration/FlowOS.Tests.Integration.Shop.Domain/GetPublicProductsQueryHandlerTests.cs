using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Shop.Domain;

/// <summary>
/// The public storefront's read (#4765): only a tenant's PUBLISHED (<see cref="Product.IsAvailable"/>)
/// products reach an anonymous visitor, and never another tenant's catalogue.
/// </summary>
public sealed class GetPublicProductsQueryHandlerTests
{
    private static ShopDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<ShopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task DiscontinuedProduct_IsExcluded()
    {
        var tenant = TenantId.New();
        using var db = CreateDb();
        var repo = new ProductRepository(db);

        var visible = Product.Create(tenant, "Mat", "Equipment", 50_000, 10);
        var discontinued = Product.Create(tenant, "Old Mat", "Equipment", 40_000, 0);
        discontinued.Discontinue();
        await repo.AddAsync(visible, CancellationToken.None);
        await repo.AddAsync(discontinued, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var handler = new GetPublicProductsQueryHandler(repo);
        var result = await handler.HandleAsync(new GetPublicProductsQuery(tenant), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("Mat", result[0].Name);
    }

    [Fact]
    public async Task ForeignTenant_ProductsNeverAppear()
    {
        var owner = TenantId.New();
        var other = TenantId.New();
        using var db = CreateDb();
        var repo = new ProductRepository(db);

        await repo.AddAsync(Product.Create(owner, "Mat", "Equipment", 50_000, 10), CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var handler = new GetPublicProductsQueryHandler(repo);
        var result = await handler.HandleAsync(new GetPublicProductsQuery(other), CancellationToken.None);

        Assert.Empty(result);
    }
}
