// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Shop.Domain;

// #11449 against a real database: a product list and the lines of an order read in an order a person can name. The product picker of «Нове замовлення» read `OrderBy(Id)` — a Guid —
// and kept only the first 50, so WHICH products it offered was arbitrary; the lines of an order are an owned collection with no id of its own, and what «first line» means (the order's
// label) depends on them coming back as they were added.
[Trait("Category", "RequiresContainer")]
[Collection(ShopPostgresCollection.Name)]
public sealed class ShopListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"shop_list_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new ShopDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ShopDbContext> Options() => new DbContextOptionsBuilder<ShopDbContext>().UseNpgsql(_connectionString).Options;

    // One save per product, the highest id first by the database's own order of a uuid (its text, hex digit by digit — .NET's Guid order is another): the provider sorts the inserts of a single SaveChanges by key, so a batch would land in id order and hide a missing tie-break.
    [Fact]
    public async Task ProductsOfATenant_ReadByName_TheIdBreaksATie_AndPagesOfTheOrderDoNotOverlap()
    {
        var tenant = TenantId.New();
        var names = new[] { "Ягода", "Бета", "Бета", "Альфа", "Бета", "Бета" };
        var products = names.Select(n => Product.Create(tenant, n, "Equipment", 50_000, 10)).OrderByDescending(p => p.Id.Value.ToString(), StringComparer.Ordinal).ToList();
        foreach (var product in products)
        {
            await using var write = new ShopDbContext(Options());
            var repository = new ProductRepository(write);
            await repository.AddAsync(product, CancellationToken.None);
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await using var ctx = new ShopDbContext(Options());
        var read = new ProductRepository(ctx);
        var all = await read.GetByTenantAsync(tenant, 0, 100, CancellationToken.None);
        var firstPage = await read.GetByTenantAsync(tenant, 0, 3, CancellationToken.None);
        var secondPage = await read.GetByTenantAsync(tenant, 3, 3, CancellationToken.None);
        var twinsByTheDatabase = await ctx.Products.Where(p => p.TenantId == tenant && p.Name == "Бета").OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();

        Assert.Equal(["Альфа", "Бета", "Бета", "Бета", "Бета", "Ягода"], all.Select(p => p.Name));
        Assert.Equal(twinsByTheDatabase, all.Where(p => p.Name == "Бета").Select(p => p.Id));
        Assert.Equal(all.Select(p => p.Id), [.. firstPage.Select(p => p.Id), .. secondPage.Select(p => p.Id)]);
    }

    [Fact]
    public async Task TheLinesOfAnOrder_ComeBackInTheOrderTheyWereAdded()
    {
        var tenant = TenantId.New();
        var lines = new[] { "Ремінь", "Блок", "Килимок", "Ґумка" }
            .Select(name => new OrderLineItem(ProductId.New(), name, 1, 10_000))
            .ToList();
        var order = Order.Place(tenant, new ShopClientId(Guid.NewGuid()), lines, Now);
        await using (var write = new ShopDbContext(Options()))
        {
            await new OrderRepository(write).AddAsync(order, CancellationToken.None);
            await write.SaveChangesAsync();
        }

        await using var ctx = new ShopDbContext(Options());
        var read = new OrderRepository(ctx);
        var byId = await read.FindAsync(order.Id, tenant, CancellationToken.None);
        var inWindow = await read.GetInWindowAsync(tenant, Now.AddHours(-1), Now.AddHours(1), CancellationToken.None);

        var expected = new[] { "Ремінь", "Блок", "Килимок", "Ґумка" };
        Assert.Equal(expected, byId!.LineItems.Select(l => l.ProductName));
        Assert.Equal(expected, Assert.Single(inWindow).LineItems.Select(l => l.ProductName));
    }
    // Pinned, not proven: the query Includes the lines, so EF appends the owner's key to the ORDER BY itself and removing the explicit ThenBy leaves this green (the same as the learning paths).
    [Fact]
    public async Task OrdersPlacedAtOneInstant_ReadTheIdAfterThePlacement()
    {
        var tenant = TenantId.New();
        var orders = Enumerable.Range(0, 4)
            .Select(_ => Order.Place(tenant, new ShopClientId(Guid.NewGuid()), [new OrderLineItem(ProductId.New(), "Ремінь", 1, 10_000)], Now))
            .OrderByDescending(o => o.Id.Value.ToString(), StringComparer.Ordinal)
            .ToList();
        foreach (var order in orders)
        {
            await using var write = new ShopDbContext(Options());
            await new OrderRepository(write).AddAsync(order, CancellationToken.None);
            await write.SaveChangesAsync();
        }

        await using var ctx = new ShopDbContext(Options());
        var byTheDatabase = await ctx.Orders.Where(o => o.TenantId == tenant).OrderBy(o => o.Id).Select(o => o.Id).ToListAsync();
        var found = await new OrderRepository(ctx).GetInWindowAsync(tenant, Now.AddHours(-1), Now.AddHours(1), CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(o => o.Id));
    }
}
