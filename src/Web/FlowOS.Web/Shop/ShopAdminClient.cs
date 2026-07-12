using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Shop;

public interface IShopAdminClient
{
    Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);

    // The «Товари» cell's read (#2512): the tenant's whole catalogue, unpaged. A product has no timestamp,
    // so there is no window to bound the cell — the catalogue itself is the bound (page-canon §6).
    Task<IReadOnlyList<ProductDto>> GetAllProductsAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken);
    Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken);
    Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken);
    Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken);
    Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken);
    Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken);
}

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one circuit-scoped
// DbContext — the hazard behind #2453. See ADR-0014, #2454. Migrated as part of the «Товари» fold (#2512):
// folding this surface puts its read on the same Blazor circuit as the rest of the feed drum.
public sealed class ShopAdminClient : IShopAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ShopAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    private async Task<TResult> InScopeAsync<THandler, TResult>(Func<THandler, Task<TResult>> run)
        where THandler : notnull
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<THandler>()).ConfigureAwait(false);
    }

    public Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => InScopeAsync<GetTenantProductsQueryHandler, PagedResult<ProductDto>>(
            h => h.HandleAsync(new GetTenantProductsQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken));

    public Task<IReadOnlyList<ProductDto>> GetAllProductsAsync(TenantId tenantId, CancellationToken cancellationToken)
        => InScopeAsync<GetAllTenantProductsQueryHandler, IReadOnlyList<ProductDto>>(
            h => h.HandleAsync(new GetAllTenantProductsQuery(tenantId), cancellationToken));

    public Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        => InScopeAsync<GetProductForEditHandler, ProductDto?>(
            h => h.HandleAsync(new GetProductForEditQuery(tenantId, new ProductId(productId)), cancellationToken));

    public Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        => InScopeAsync<CreateProductHandler, ProductDto>(
            h => h.HandleAsync(new CreateProductCommand(tenantId, name, category, priceKopecks, stock, isAvailable), cancellationToken));

    public Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        => InScopeAsync<UpdateProductHandler, ProductDto>(
            h => h.HandleAsync(new UpdateProductCommand(tenantId, new ProductId(productId), name, category, priceKopecks, stock, isAvailable), cancellationToken));

    public Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        => InScopeAsync<DiscontinueProductHandler, ProductDto>(
            h => h.HandleAsync(new DiscontinueProductCommand(tenantId, new ProductId(productId)), cancellationToken));

    public Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => InScopeAsync<GetTenantOrdersQueryHandler, PagedResult<OrderDto>>(
            h => h.HandleAsync(new GetTenantOrdersQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken));

    public Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken)
        => InScopeAsync<PlaceOrderHandler, OrderDto>(
            h => h.HandleAsync(new PlaceOrderCommand(tenantId, new ShopClientId(clientId), items), cancellationToken));

    public Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
        => InScopeAsync<CancelOrderHandler, OrderDto>(
            h => h.HandleAsync(new CancelOrderCommand(tenantId, new OrderId(orderId)), cancellationToken));
}
