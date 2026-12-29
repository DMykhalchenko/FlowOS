using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2520 — «Замовлення», the folded /admin/shop/orders screen. The first cell with a DESTRUCTIVE next-move.
public sealed class OrdersFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset From = To.AddDays(-90);

    [Fact]
    public async Task GetAsync_NamesTheClientAndSaysWhatWasOrdered()
    {
        var source = Source(Order("Daria Koval", "Pending", ("Yoga mat", 1, 120000)));

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Equal("Yoga mat", item.Title);          // one item names itself; «×1» says nothing
        Assert.Contains("Daria Koval", item.StudioName);
        Assert.Contains("awaiting payment", item.StudioName);
    }

    // Board FeedOrders (#13661): «what · total» under the client, the state at the end of the row, no figure column.
    [Theory]
    [InlineData("Pending", "awaiting payment", RowWordTone.Ink)]
    [InlineData("Confirmed", "new", RowWordTone.Ink)]
    [InlineData("Issued", "handed over", RowWordTone.Take)]
    [InlineData("Cancelled", "cancelled", RowWordTone.Muted)]
    public async Task GetAsync_TheRow_SaysWhatAndHowMuchUnderTheName_AndTheStateAtItsEnd(string status, string word, RowWordTone tone)
    {
        var source = Source(Order("Daria Koval", status, ("Yoga mat", 2, 120000)));

        var row = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None)).ListRow!;

        Assert.Equal("Daria Koval", row.Name);
        Assert.Equal($"Yoga mat ×2 · {AdminMoneyDisplay.Format(120000)}", row.Detail);
        Assert.Equal(word, row.Word);
        Assert.Equal(tone, row.Status);
        Assert.Null(row.Amount);
    }

    // An order row that says only "Client · ₴900" hides what was bought — so several items are COUNTED on
    // the row, and the sheet carries the full list.
    [Fact]
    public async Task GetAsync_SeveralItems_AreCountedOnTheRow()
    {
        var source = Source(Order("Daria Koval", "Pending", ("Yoga mat", 1, 120000), ("T-shirt", 2, 90000)));

        Assert.Equal("2 items", Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None)).Title);
    }

    // An order still to hand over opens the shop's own panel (ShopOrderFlow, #10828 layer 4b), as «Магазин» counts it: Confirmed and Pending.
    // A handed-over or cancelled order has nothing to do any more and opens the read-only sheet.
    [Fact]
    public async Task GetAsync_OnlyAnOrderStillToHandOver_IsOpen()
    {
        var source = Source(
            Order("Daria Koval", "Pending", ("Yoga mat", 1, 120000)),
            Order("Oleh P.", "Confirmed", ("T-shirt", 1, 45000)),
            Order("Iryna L.", "Cancelled", ("Candle", 1, 30000)),
            Order("Petro K.", "Issued", ("Strap", 1, 28000)));

        var items = (await source.GetAsync(TenantId, From, To, CancellationToken.None)).OfType<OrderFeedItem>().ToList();

        Assert.True(items.Single(i => i.Order.Status == "Confirmed").IsOpen);
        Assert.True(items.Single(i => i.Order.Status == "Pending").IsOpen);
        Assert.False(items.Single(i => i.Order.Status == "Cancelled").IsOpen);
        Assert.False(items.Single(i => i.Order.Status == "Issued").IsOpen);
    }

    // Status is what places the row on the axis — the source must not filter it away.
    [Fact]
    public async Task GetAsync_CarriesEveryStatus_NotJustPending()
    {
        var source = Source(
            Order("A", "Pending", ("Mat", 1, 1000)),
            Order("B", "Confirmed", ("Mat", 1, 1000)),
            Order("C", "Cancelled", ("Mat", 1, 1000)));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(3, items.Count);
        Assert.Single(items.OfType<OrderFeedItem>(), i => i.IsPending);
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_IsEmpty_NotAnError()
        => Assert.Empty(await Source().GetAsync(TenantId, From, To, CancellationToken.None));

    // #5698 — a face present/absent pair: the row's subject is the client who ordered.
    [Fact]
    public async Task GetAsync_AClientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var order = Order("Daria Koval", "Pending", clientActorId: actorId, ("Yoga mat", 1, 120000));
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/daria.jpg" }, order);

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Equal("media/daria.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnlinkedClient_HasNoFace()
    {
        var order = Order("Daria Koval", "Pending", clientActorId: null, ("Yoga mat", 1, 120000));

        var item = Assert.Single(await Source(order).GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    private static TenantOrderView Order(string client, string status, Guid? clientActorId, params (string Name, int Qty, long Total)[] items) =>
        new(Guid.NewGuid(), Guid.NewGuid(), client, status,
            items.Sum(i => i.Total), DateTimeOffset.UtcNow.AddDays(-1),
            [.. items.Select(i => new OrderLineItemDto(Guid.NewGuid(), i.Name, i.Qty, i.Total / Math.Max(i.Qty, 1), i.Total))],
            clientActorId);

    private static TenantOrderView Order(string client, string status, params (string Name, int Qty, long Total)[] items) =>
        Order(client, status, clientActorId: null, items);

    private static OrdersFeedSource Source(params TenantOrderView[] orders) => Source(faces: null, orders);

    private static OrdersFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params TenantOrderView[] orders) =>
        new(new FakeShopAdminClient(orders), Localizer(), new FakePersonAvatarClient(faces));

    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeShopAdminClient : IShopAdminClient
    {
        private readonly IReadOnlyList<TenantOrderView> _orders;
        public FakeShopAdminClient(IReadOnlyList<TenantOrderView> orders) => _orders = orders;

        public Task<IReadOnlyList<TenantOrderView>> GetOrdersInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult(_orders);

        public Task<bool> IsProAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProductDto>> GetAllProductsAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto> SetProductImageAsync(TenantId tenantId, Guid productId, string contentType, Stream stream, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken ct) => throw new NotSupportedException();
        public Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken ct) => throw new NotSupportedException();
        public Task<OrderDto> IssueOrderAsync(TenantId tenantId, Guid orderId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto> SetLowStockThresholdAsync(TenantId tenantId, Guid productId, int? threshold, CancellationToken ct) => throw new NotSupportedException();
    }
}
