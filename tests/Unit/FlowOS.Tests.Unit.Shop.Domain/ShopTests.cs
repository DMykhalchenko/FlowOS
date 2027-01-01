using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.Events;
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
    public int Saves { get; private set; }
    public Task SaveChangesAsync(CancellationToken ct) { Saves++; return Task.CompletedTask; }
}

file sealed class FakeOrderRepository : IOrderRepository
{
    public Task<IReadOnlyList<Order>> GetPendingPlacedBeforeAsync(DateTimeOffset cutoff, int skip, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    private readonly List<Order> _store = [];
    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id && o.TenantId == tenantId));
    public Task<IReadOnlyList<Order>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.TenantId == tenantId && o.PlacedAt >= from && o.PlacedAt <= to).OrderByDescending(o => o.PlacedAt).ToList());

    public Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.TenantId == tenantId).Skip(skip).Take(take).ToList());
    public Task<IReadOnlyList<Order>> GetByClientAsync(TenantId tenantId, ShopClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.TenantId == tenantId && o.ClientId == clientId).ToList());
    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.Count(o => o.TenantId == tenantId));
    public Task AddAsync(Order o, CancellationToken ct) { _store.Add(o); return Task.CompletedTask; }
    public int Saves { get; private set; }
    public Task SaveChangesAsync(CancellationToken ct) { Saves++; return Task.CompletedTask; }
}

public sealed class ShopTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ShopClientId Client = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // ── Product ──────────────────────────────────────────────────────────

    [Fact]
    public void CreateProduct_ValidInput_EmitsProductCreated()
    {
        var p = Product.Create(Tenant, "Yoga Mat", "Equipment", 50000, 10);
        Assert.True(p.IsAvailable);
        Assert.Single(p.DomainEvents.OfType<ProductCreated>());
    }

    [Fact]
    public void CreateProduct_ZeroPrice_Throws()
        => Assert.Throws<InvalidOperationException>(() => Product.Create(Tenant, "X", "Y", 0, 1));

    [Fact]
    public void ReserveStock_ReducesCount()
    {
        var p = Product.Create(Tenant, "Mat", "E", 100, 5);
        p.ReserveStock(3);
        Assert.Equal(2, p.StockCount);
    }

    [Fact]
    public void ReserveStock_Insufficient_Throws()
    {
        var p = Product.Create(Tenant, "Mat", "E", 100, 1);
        Assert.Throws<InvalidOperationException>(() => p.ReserveStock(2));
    }

    [Fact]
    public void ReleaseStock_RestoresCount()
    {
        var p = Product.Create(Tenant, "Mat", "E", 100, 3);
        p.ReserveStock(2);
        p.ReleaseStock(2);
        Assert.Equal(3, p.StockCount);
    }

    [Fact]
    public void CreateProduct_DefaultsToAvailable()
    {
        var p = Product.Create(Tenant, "Mat", "E", 100, 5);
        Assert.True(p.IsAvailable);
        p.ReserveStock(1);
        Assert.Equal(4, p.StockCount);
    }

    [Fact]
    public void CreateProduct_Hidden_YieldsUnavailableProduct()
    {
        var p = Product.Create(Tenant, "Mat", "E", 100, 5, isAvailable: false);
        Assert.False(p.IsAvailable);
        Assert.Throws<InvalidOperationException>(() => p.ReserveStock(1));
    }

    // ── Product.UpdateDetails (#1414) ──────────────────────────────────────

    [Fact]
    public void UpdateDetails_ChangesEditableFields()
    {
        var p = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        p.UpdateDetails("Premium Mat", "Gear", 75000, 4, isAvailable: false);

        Assert.Equal("Premium Mat", p.Name);
        Assert.Equal("Gear", p.Category);
        Assert.Equal(75000, p.PriceKopecks);
        Assert.Equal(4, p.StockCount);
        Assert.False(p.IsAvailable);
    }

    [Fact]
    public void UpdateDetails_TrimsNameAndCategory()
    {
        var p = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        p.UpdateDetails("  Premium Mat  ", "  Gear  ", 60000, 5, isAvailable: true);

        Assert.Equal("Premium Mat", p.Name);
        Assert.Equal("Gear", p.Category);
    }

    [Fact]
    public void UpdateDetails_ZeroPrice_Throws()
    {
        var p = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        var ex = Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("Mat", "Equipment", 0, 10, true));
        Assert.Equal("shop.product_price_invalid", ex.Message);
    }

    [Fact]
    public void UpdateDetails_NegativeStock_Throws()
    {
        var p = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        var ex = Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("Mat", "Equipment", 50000, -1, true));
        Assert.Equal("shop.product_stock_invalid", ex.Message);
    }

    [Fact]
    public void UpdateDetails_EmptyName_Throws()
    {
        var p = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        Assert.Throws<ArgumentException>(() => p.UpdateDetails("  ", "Equipment", 50000, 10, true));
    }

    // ── UpdateProductHandler (#1414) ───────────────────────────────────────

    [Fact]
    public async Task UpdateProductHandler_ExistingProduct_AppliesChanges()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);

        var dto = await new UpdateProductHandler(repo).HandleAsync(
            new UpdateProductCommand(Tenant, product.Id, "Premium Mat", "Gear", 75000, 3, false), CancellationToken.None);

        Assert.Equal("Premium Mat", dto.Name);
        Assert.Equal(75000, dto.PriceKopecks);
        Assert.Equal(3, dto.StockCount);
        Assert.False(dto.IsAvailable);
    }

    [Fact]
    public async Task UpdateProductHandler_NotFound_Throws()
    {
        var repo = new FakeProductRepository();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateProductHandler(repo).HandleAsync(
                new UpdateProductCommand(Tenant, ProductId.New(), "X", "Y", 100, 1, true), CancellationToken.None));
        Assert.Equal("shop.product_not_found", ex.Message);
    }

    [Fact]
    public async Task UpdateProductHandler_WrongTenant_NotFound()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateProductHandler(repo).HandleAsync(
                new UpdateProductCommand(TenantId.New(), product.Id, "X", "Y", 100, 1, true), CancellationToken.None));
        Assert.Equal("shop.product_not_found", ex.Message);
    }

    // ── DiscontinueProductHandler (#1414) ──────────────────────────────────

    [Fact]
    public async Task DiscontinueProductHandler_ExistingProduct_MakesUnavailable()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);

        var dto = await new DiscontinueProductHandler(repo).HandleAsync(
            new DiscontinueProductCommand(Tenant, product.Id), CancellationToken.None);

        Assert.False(dto.IsAvailable);
    }

    [Fact]
    public async Task DiscontinueProductHandler_NotFound_Throws()
    {
        var repo = new FakeProductRepository();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DiscontinueProductHandler(repo).HandleAsync(
                new DiscontinueProductCommand(Tenant, ProductId.New()), CancellationToken.None));
        Assert.Equal("shop.product_not_found", ex.Message);
    }

    // ── SetProductAvailabilityHandler (#7602, DEC-329 S6) ──────────────────

    [Fact]
    public async Task SetProductAvailability_IsReversible_AndLeavesTheRestOfTheProductAlone()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);
        var handler = new SetProductAvailabilityHandler(repo);

        var off = await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, product.Id, false), CancellationToken.None);
        Assert.False(off.IsAvailable);
        var on = await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, product.Id, true), CancellationToken.None);

        Assert.True(on.IsAvailable);
        Assert.Equal("Mat", on.Name);
        Assert.Equal(50000, on.PriceKopecks);
        Assert.Equal(10, on.StockCount);
    }

    [Fact]
    public async Task SetProductAvailability_IsIdempotent()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);
        var handler = new SetProductAvailabilityHandler(repo);

        await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, product.Id, true), CancellationToken.None);
        var off1 = await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, product.Id, false), CancellationToken.None);
        var off2 = await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, product.Id, false), CancellationToken.None);

        Assert.False(off1.IsAvailable);
        Assert.False(off2.IsAvailable);
    }

    [Fact]
    public async Task SetProductAvailability_AnUnavailableProduct_CannotBeReserved_UntilItIsOnSaleAgain()
    {
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        product.MarkUnavailable();
        var ex = Assert.Throws<InvalidOperationException>(() => product.ReserveStock(1));
        Assert.Equal("shop.product_unavailable", ex.Message);

        product.MarkAvailable();
        product.ReserveStock(1);

        Assert.Equal(9, product.StockCount);
    }

    [Fact]
    public async Task SetProductAvailability_NotFound_Throws()
    {
        var repo = new FakeProductRepository();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetProductAvailabilityHandler(repo).HandleAsync(new SetProductAvailabilityCommand(Tenant, ProductId.New(), true), CancellationToken.None));
        Assert.Equal("shop.product_not_found", ex.Message);
    }

    // ── GetProductForEditHandler (#1414) ───────────────────────────────────

    [Fact]
    public async Task GetProductForEdit_ExistingProduct_ReturnsEditableFields()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);

        var dto = await new GetProductForEditHandler(repo).HandleAsync(
            new GetProductForEditQuery(Tenant, product.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("Mat", dto!.Name);
        Assert.Equal(50000, dto.PriceKopecks);
        Assert.Equal(10, dto.StockCount);
    }

    [Fact]
    public async Task GetProductForEdit_WrongTenant_ReturnsNull()
    {
        var repo = new FakeProductRepository();
        var product = Product.Create(Tenant, "Mat", "Equipment", 50000, 10);
        await repo.AddAsync(product, CancellationToken.None);

        var dto = await new GetProductForEditHandler(repo).HandleAsync(
            new GetProductForEditQuery(TenantId.New(), product.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    // ── Order ─────────────────────────────────────────────────────────────

    [Fact]
    public void PlaceOrder_CalculatesTotal()
    {
        var item = new OrderLineItem(ProductId.New(), "Mat", 2, 50000);
        var order = Order.Place(Tenant, Client, [item], Now);
        Assert.Equal(100000, order.TotalKopecks);
        Assert.Single(order.DomainEvents.OfType<OrderPlaced>());
    }

    [Fact]
    public void PlaceOrder_EmptyItems_Throws()
        => Assert.Throws<InvalidOperationException>(() => Order.Place(Tenant, Client, [], Now));

    [Fact]
    public void CancelOrder_EmitsOrderCancelled()
    {
        var order = Order.Place(Tenant, Client, [new OrderLineItem(ProductId.New(), "Mat", 1, 50000)], Now);
        order.Cancel(Now);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Single(order.DomainEvents.OfType<OrderCancelled>());
    }

    [Fact]
    public void CancelOrder_Idempotent()
    {
        var order = Order.Place(Tenant, Client, [new OrderLineItem(ProductId.New(), "Mat", 1, 50000)], Now);
        order.Cancel(Now);
        order.Cancel(Now);
        Assert.Single(order.DomainEvents.OfType<OrderCancelled>());
    }

    // ── PlaceOrderHandler ─────────────────────────────────────────────────

    [Fact]
    public async Task PlaceOrderHandler_ReservesStockAndCreatesOrder()
    {
        var productRepo = new FakeProductRepository();
        var orderRepo = new FakeOrderRepository();
        var product = Product.Create(Tenant, "Mat", "E", 50000, 10);
        await productRepo.AddAsync(product, CancellationToken.None);

        var dto = await new PlaceOrderHandler(productRepo, orderRepo).HandleAsync(
            new PlaceOrderCommand(Tenant, Client, [new OrderItemRequest(product.Id.Value, 3)]),
            CancellationToken.None);

        Assert.Equal(150000, dto.TotalKopecks);
        Assert.Equal(7, product.StockCount);
    }

    // #14019 — an order sent again under its own name is the order already placed; the name of another client's order is refused, and another space does not know it.
    [Fact]
    public async Task PlaceOrderHandler_SameOrderSentAgain_IsOneOrder_OfItsClientAndSpaceOnly()
    {
        var productRepo = new FakeProductRepository();
        var orderRepo = new FakeOrderRepository();
        var product = Product.Create(Tenant, "Mat", "E", 50000, 3);
        await productRepo.AddAsync(product, CancellationToken.None);
        var handler = new PlaceOrderHandler(productRepo, orderRepo);
        var command = new PlaceOrderCommand(Tenant, Client, [new OrderItemRequest(product.Id.Value, 3)], OrderId.New());

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var again = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(command.OrderId!.Value.Value, first.Id);
        Assert.Equal((first.Id, first.TotalKopecks), (again.Id, again.TotalKopecks));
        Assert.Equal(0, product.StockCount);
        Assert.Equal(1, await orderRepo.CountByTenantAsync(Tenant, CancellationToken.None));
        Assert.Equal("shop.concurrent_change", (await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command with { ClientId = new ShopClientId(Guid.NewGuid()) }, CancellationToken.None))).Message);
        Assert.Null(await orderRepo.FindAsync(command.OrderId.Value, TenantId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task PlaceOrderHandler_ProductNotFound_Throws()
    {
        var productRepo = new FakeProductRepository();
        var orderRepo = new FakeOrderRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PlaceOrderHandler(productRepo, orderRepo).HandleAsync(
                new PlaceOrderCommand(Tenant, Client, [new OrderItemRequest(Guid.NewGuid(), 1)]),
                CancellationToken.None));
    }

    [Fact]
    public async Task CancelOrderHandler_RestoresStock()
    {
        var productRepo = new FakeProductRepository();
        var orderRepo = new FakeOrderRepository();
        var product = Product.Create(Tenant, "Mat", "E", 50000, 5);
        await productRepo.AddAsync(product, CancellationToken.None);

        var placed = await new PlaceOrderHandler(productRepo, orderRepo).HandleAsync(
            new PlaceOrderCommand(Tenant, Client, [new OrderItemRequest(product.Id.Value, 2)]),
            CancellationToken.None);

        Assert.Equal(3, product.StockCount);

        await new CancelOrderHandler(orderRepo, productRepo).HandleAsync(
            new CancelOrderCommand(Tenant, new OrderId(placed.Id)),
            CancellationToken.None);

        Assert.Equal(5, product.StockCount);
    }

    // #9392 — the lapse sweep works from a list read earlier, so it can cancel an order somebody has just cancelled: the stock comes back once.
    [Fact]
    public async Task CancelOrderHandler_HandledTwice_ReleasesStockOnce()
    {
        var productRepo = new FakeProductRepository();
        var orderRepo = new FakeOrderRepository();
        var product = Product.Create(Tenant, "Mat", "E", 50000, 5);
        await productRepo.AddAsync(product, CancellationToken.None);
        var placed = await new PlaceOrderHandler(productRepo, orderRepo).HandleAsync(
            new PlaceOrderCommand(Tenant, Client, [new OrderItemRequest(product.Id.Value, 2)]), CancellationToken.None);
        var handler = new CancelOrderHandler(orderRepo, productRepo);

        await handler.HandleAsync(new CancelOrderCommand(Tenant, new OrderId(placed.Id)), CancellationToken.None);
        await handler.HandleAsync(new CancelOrderCommand(Tenant, new OrderId(placed.Id)), CancellationToken.None);

        Assert.Equal(5, product.StockCount);
    }

    // #12073 — the stock taken and the order written commit in ONE save (the two repositories share the module's unit of work); a separate stock save
    // committed before the order's, so a failure between them lost the stock. Cancelling gives the stock back in the same save as the cancellation.
    [Fact]
    public async Task PlaceAndCancel_EachCommitInASingleSave()
    {
        var productRepo = new FakeProductRepository();
        var orderRepo = new FakeOrderRepository();
        var product = Product.Create(Tenant, "Mat", "E", 50000, 5);
        await productRepo.AddAsync(product, CancellationToken.None);

        var placed = await new PlaceOrderHandler(productRepo, orderRepo).HandleAsync(
            new PlaceOrderCommand(Tenant, Client, [new OrderItemRequest(product.Id.Value, 2)]),
            CancellationToken.None);

        Assert.Equal((0, 1), (productRepo.Saves, orderRepo.Saves));

        await new CancelOrderHandler(orderRepo, productRepo).HandleAsync(new CancelOrderCommand(Tenant, new OrderId(placed.Id)), CancellationToken.None);

        Assert.Equal((0, 2), (productRepo.Saves, orderRepo.Saves));
    }

    // ── CreateProductHandler ──────────────────────────────────────────────

    [Fact]
    public async Task CreateProductHandler_DefaultsToAvailable()
    {
        var productRepo = new FakeProductRepository();

        var dto = await new CreateProductHandler(productRepo).HandleAsync(
            new CreateProductCommand(Tenant, "Mat", "E", 50000, 10),
            CancellationToken.None);

        Assert.True(dto.IsAvailable);
    }

    [Fact]
    public async Task CreateProductHandler_HiddenStatus_CreatesUnavailableProduct()
    {
        var productRepo = new FakeProductRepository();

        var dto = await new CreateProductHandler(productRepo).HandleAsync(
            new CreateProductCommand(Tenant, "Mat", "E", 50000, 10, IsAvailable: false),
            CancellationToken.None);

        Assert.False(dto.IsAvailable);
    }
}

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every shop order of the retired client moves onto the survivor.
public sealed class MoveShopOrdersOnClientsMergedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ShopClientId Survivor = new(Guid.NewGuid());
    private static readonly ShopClientId Retired = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task<Order> PlaceAsync(IOrderRepository orders, TenantId tenant, ShopClientId client)
    {
        var order = Order.Place(tenant, client, [new OrderLineItem(ProductId.New(), "Mat", 1, 50000)], Now);
        await orders.AddAsync(order, CancellationToken.None);
        return order;
    }

    [Fact]
    public async Task EveryOrderOfTheRetiredClient_MovesOntoTheSurvivor_WhateverItsState()
    {
        var orders = new FakeOrderRepository();
        var confirmed = await PlaceAsync(orders, Tenant, Retired);
        var issued = await PlaceAsync(orders, Tenant, Retired);
        confirmed.Confirm(Now);
        issued.Confirm(Now);
        issued.Issue(Now);
        var cancelled = await PlaceAsync(orders, Tenant, Retired);
        cancelled.Cancel(Now);

        var moved = await new MoveShopOrdersOnClientsMergedHandler(orders, new FixedClock())
            .HandleAsync(new MoveShopOrdersOnClientsMergedCommand(Tenant, Survivor, Retired), CancellationToken.None);

        Assert.Equal(3, moved);
        Assert.All(new[] { confirmed, issued, cancelled }, o => Assert.Equal(Survivor, o.ClientId));
        Assert.Equal(OrderStatus.Confirmed, confirmed.Status);
        Assert.Equal(OrderStatus.Issued, issued.Status);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Equal(50000, confirmed.TotalKopecks);
        Assert.Single(confirmed.DomainEvents.OfType<OrderMovedOnClientMerge>());
    }

    [Fact]
    public async Task AnotherClientsOrder_AndAnotherTenantsOrder_AreNotReached()
    {
        var orders = new FakeOrderRepository();
        var bystander = new ShopClientId(Guid.NewGuid());
        var mine = await PlaceAsync(orders, Tenant, bystander);
        var foreign = await PlaceAsync(orders, TenantId.New(), Retired);

        var moved = await new MoveShopOrdersOnClientsMergedHandler(orders, new FixedClock())
            .HandleAsync(new MoveShopOrdersOnClientsMergedCommand(Tenant, Survivor, Retired), CancellationToken.None);

        Assert.Equal(0, moved);
        Assert.Equal(bystander, mine.ClientId);
        Assert.Equal(Retired, foreign.ClientId);
    }

    [Fact]
    public async Task CalledTwice_TheSecondRunFindsNothingLeft()
    {
        var orders = new FakeOrderRepository();
        await PlaceAsync(orders, Tenant, Retired);
        var handler = new MoveShopOrdersOnClientsMergedHandler(orders, new FixedClock());
        var command = new MoveShopOrdersOnClientsMergedCommand(Tenant, Survivor, Retired);

        Assert.Equal(1, await handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal(0, await handler.HandleAsync(command, CancellationToken.None));
    }
}
