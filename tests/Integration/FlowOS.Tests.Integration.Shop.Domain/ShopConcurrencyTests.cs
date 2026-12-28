// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Shop.Domain;

// #12073 against a real database: two writers of one product or one order. The loser has already read the row (its context tracks it, as a
// host's circuit does between the read and the click) when the winner commits; without a row version it saved over the winner — the last unit
// sold twice, an order both issued and cancelled. Now it is refused with shop.concurrent_change and the winner's state stands.
[Trait("Category", "RequiresContainer")]
[Collection(ShopPostgresCollection.Name)]
public sealed class ShopConcurrencyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private string _connectionString = "";

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"shop_concurrency_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new ShopDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ShopDbContext> Options() => new DbContextOptionsBuilder<ShopDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<Product> SeedProductAsync(int stock)
    {
        var product = Product.Create(Tenant, $"Mat {Guid.NewGuid():N}", "Equipment", 50_000, stock);
        await using var ctx = new ShopDbContext(Options());
        var repository = new ProductRepository(ctx);
        await repository.AddAsync(product, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return product;
    }

    private static PlaceOrderHandler Place(ShopDbContext ctx) => new(new ProductRepository(ctx), new OrderRepository(ctx));

    private static PlaceOrderCommand OrderOf(Product product, int quantity) => new(Tenant, new ShopClientId(Guid.NewGuid()), [new OrderItemRequest(product.Id.Value, quantity)]);

    [Fact]
    public async Task TwoOrdersForTheLastUnit_TheSecondIsRefused_AndTheStockIsNotOversold()
    {
        var product = await SeedProductAsync(stock: 1);
        await using var loser = new ShopDbContext(Options());
        Assert.Equal(1, (await new ProductRepository(loser).FindAsync(product.Id, Tenant, CancellationToken.None))!.StockCount);

        await using (var winner = new ShopDbContext(Options()))
            await Place(winner).HandleAsync(OrderOf(product, 1), CancellationToken.None);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Place(loser).HandleAsync(OrderOf(product, 1), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Shop.ConcurrentChange, refused.Message);
        await using var read = new ShopDbContext(Options());
        Assert.Equal(0, (await read.Products.SingleAsync(p => p.Id == product.Id)).StockCount);
        Assert.Equal(1, await read.Orders.CountAsync());
    }

    [Fact]
    public async Task TheLapseSweepReads_OnlyOrdersStillWaitingFromBeforeTheCutoff()
    {
        var product = await SeedProductAsync(stock: 5);
        OrderId waiting, paid;
        await using (var place = new ShopDbContext(Options()))
            waiting = new OrderId((await Place(place).HandleAsync(OrderOf(product, 1), CancellationToken.None)).Id);
        await using (var place = new ShopDbContext(Options()))
            paid = new OrderId((await Place(place).HandleAsync(OrderOf(product, 1), CancellationToken.None)).Id);
        await using (var confirm = new ShopDbContext(Options()))
            await new ConfirmOrderHandler(new OrderRepository(confirm), new FixedClock()).HandleAsync(new ConfirmOrderCommand(Tenant, paid), CancellationToken.None);

        await using var read = new ShopDbContext(Options());
        var placedAt = (await read.Orders.SingleAsync(o => o.Id == waiting)).PlacedAt;
        var repository = new OrderRepository(read);

        Assert.Empty(await repository.GetPendingPlacedBeforeAsync(placedAt, 0, 10, CancellationToken.None));
        var due = await repository.GetPendingPlacedBeforeAsync(placedAt.AddDays(1), 0, 10, CancellationToken.None);
        Assert.Contains(due, o => o.Id == waiting);
        Assert.DoesNotContain(due, o => o.Id == paid);
    }

    [Fact]
    public async Task AnOrderIssuedWhileAnotherHostCancelsIt_TheCancellationIsRefused_AndNoStockComesBack()
    {
        var product = await SeedProductAsync(stock: 5);
        OrderId orderId;
        await using (var place = new ShopDbContext(Options()))
            orderId = new OrderId((await Place(place).HandleAsync(OrderOf(product, 2), CancellationToken.None)).Id);
        await using (var confirm = new ShopDbContext(Options()))
            await new ConfirmOrderHandler(new OrderRepository(confirm), new FixedClock()).HandleAsync(new ConfirmOrderCommand(Tenant, orderId), CancellationToken.None);

        await using var canceller = new ShopDbContext(Options());
        Assert.Equal(OrderStatus.Confirmed, (await new OrderRepository(canceller).FindAsync(orderId, Tenant, CancellationToken.None))!.Status);

        await using (var issuer = new ShopDbContext(Options()))
            await new IssueOrderHandler(new OrderRepository(issuer), new FixedClock()).HandleAsync(new IssueOrderCommand(Tenant, orderId), CancellationToken.None);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelOrderHandler(new OrderRepository(canceller), new ProductRepository(canceller)).HandleAsync(new CancelOrderCommand(Tenant, orderId), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Shop.ConcurrentChange, refused.Message);
        await using var read = new ShopDbContext(Options());
        var order = await read.Orders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OrderStatus.Issued, order.Status);
        Assert.Null(order.CancelledAt);
        Assert.Equal(3, (await read.Products.SingleAsync(p => p.Id == product.Id)).StockCount);
    }

    // The refused writer's context is cleared, so trying again reads the winner's state and is judged on it, rather than refused forever on a
    // stale row (or saving the order it was refused for along with the new one).
    [Fact]
    public async Task AfterARefusal_TryingAgainInTheSameScope_IsJudgedOnTheWinnersStock()
    {
        var product = await SeedProductAsync(stock: 2);
        await using var loser = new ShopDbContext(Options());
        await new ProductRepository(loser).FindAsync(product.Id, Tenant, CancellationToken.None);
        await using (var winner = new ShopDbContext(Options()))
            await Place(winner).HandleAsync(OrderOf(product, 1), CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Place(loser).HandleAsync(OrderOf(product, 1), CancellationToken.None));

        await Place(loser).HandleAsync(OrderOf(product, 1), CancellationToken.None);

        await using var read = new ShopDbContext(Options());
        Assert.Equal(0, (await read.Products.SingleAsync(p => p.Id == product.Id)).StockCount);
        Assert.Equal(2, await read.Orders.CountAsync());
    }
}
