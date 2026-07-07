using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Web.Shop;

public interface IShopAdminClient
{
    Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken);
    Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken);
    Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken);
    Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken);
    Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken);
    Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken);
}

public sealed class ShopAdminClient : IShopAdminClient
{
    private readonly GetTenantProductsQueryHandler _getProducts;
    private readonly GetProductForEditHandler _getProductForEdit;
    private readonly CreateProductHandler _createProduct;
    private readonly UpdateProductHandler _updateProduct;
    private readonly DiscontinueProductHandler _discontinueProduct;
    private readonly GetTenantOrdersQueryHandler _getOrders;
    private readonly PlaceOrderHandler _placeOrder;
    private readonly CancelOrderHandler _cancelOrder;

    public ShopAdminClient(
        GetTenantProductsQueryHandler getProducts,
        GetProductForEditHandler getProductForEdit,
        CreateProductHandler createProduct,
        UpdateProductHandler updateProduct,
        DiscontinueProductHandler discontinueProduct,
        GetTenantOrdersQueryHandler getOrders,
        PlaceOrderHandler placeOrder,
        CancelOrderHandler cancelOrder)
    {
        _getProducts = getProducts;
        _getProductForEdit = getProductForEdit;
        _createProduct = createProduct;
        _updateProduct = updateProduct;
        _discontinueProduct = discontinueProduct;
        _getOrders = getOrders;
        _placeOrder = placeOrder;
        _cancelOrder = cancelOrder;
    }

    public Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => _getProducts.HandleAsync(new GetTenantProductsQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken);

    public Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        => _getProductForEdit.HandleAsync(new GetProductForEditQuery(tenantId, new ProductId(productId)), cancellationToken);

    public Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        => _createProduct.HandleAsync(new CreateProductCommand(tenantId, name, category, priceKopecks, stock, isAvailable), cancellationToken);

    public Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        => _updateProduct.HandleAsync(new UpdateProductCommand(tenantId, new ProductId(productId), name, category, priceKopecks, stock, isAvailable), cancellationToken);

    public Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        => _discontinueProduct.HandleAsync(new DiscontinueProductCommand(tenantId, new ProductId(productId)), cancellationToken);

    public Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => _getOrders.HandleAsync(new GetTenantOrdersQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken);

    public Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken)
        => _placeOrder.HandleAsync(new PlaceOrderCommand(tenantId, new ShopClientId(clientId), items), cancellationToken);

    public Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
        => _cancelOrder.HandleAsync(new CancelOrderCommand(tenantId, new OrderId(orderId)), cancellationToken);
}
