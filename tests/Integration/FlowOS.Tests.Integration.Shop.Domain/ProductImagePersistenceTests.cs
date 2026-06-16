using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Shop.Domain;

/// <summary>
/// EF persistence + tenant-isolation coverage for the Shop product image (#1183): the inline
/// <see cref="MediaRef"/> round-trips through the value converter, and a foreign tenant cannot
/// read another tenant's product (so it cannot reach that product's image ref).
/// </summary>
public sealed class ProductImagePersistenceTests
{
    private static ShopDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<ShopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task ImageRef_RoundTripsThroughTheValueConverter()
    {
        var tenant = TenantId.New();
        var image = MediaRef.From("t.deadbeefdeadbeefdeadbeefdeadbeef.cafef00dcafef00dcafef00dcafef00d");

        using (var db = CreateDb())
        {
            var repo = new ProductRepository(db);
            var product = Product.Create(tenant, "Mat", "Equipment", 50000, 10);
            product.SetImage(image);
            await repo.AddAsync(product, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);

            var reloaded = await repo.FindAsync(product.Id, tenant, CancellationToken.None);
            Assert.NotNull(reloaded);
            Assert.Equal(image, reloaded!.Image);
        }
    }

    [Fact]
    public async Task NullImage_RoundTripsAsNull()
    {
        var tenant = TenantId.New();
        using var db = CreateDb();
        var repo = new ProductRepository(db);
        var product = Product.Create(tenant, "Block", "Equipment", 20000, 5);
        await repo.AddAsync(product, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var reloaded = await repo.FindAsync(product.Id, tenant, CancellationToken.None);
        Assert.NotNull(reloaded);
        Assert.Null(reloaded!.Image);
    }

    [Fact]
    public async Task ForeignTenant_CannotReadProductOrItsImageRef()
    {
        var owner = TenantId.New();
        var other = TenantId.New();
        using var db = CreateDb();
        var repo = new ProductRepository(db);
        var product = Product.Create(owner, "Mat", "Equipment", 50000, 10);
        product.SetImage(MediaRef.From("t.deadbeefdeadbeefdeadbeefdeadbeef.cafef00dcafef00dcafef00dcafef00d"));
        await repo.AddAsync(product, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        Assert.Null(await repo.FindAsync(product.Id, other, CancellationToken.None));
    }
}
