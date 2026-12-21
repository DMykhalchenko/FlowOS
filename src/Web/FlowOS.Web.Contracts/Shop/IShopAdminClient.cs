// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Shop;

// A row of the «Замовлення» cell (#2520): an order with its client named and its line items intact — the
// line items ARE the order, and a row that says only "Client · ₴900" hides what was actually bought.
public sealed record TenantOrderView(
    Guid OrderId,
    Guid ClientId,
    string? ClientDisplayName,
    string Status,
    long TotalKopecks,
    DateTimeOffset PlacedAt,
    IReadOnlyList<OrderLineItemDto> LineItems,
    // #5698 — the client's platform actor, when linked, so the Web layer can resolve their face.
    Guid? ClientActorId = null,
    DateTimeOffset? IssuedAt = null,
    DateTimeOffset? CancelledAt = null);

public interface IShopAdminClient
{
    // #3181 — Shop is a Pro capability. The create/edit/place-order FORM pages ask this before rendering so
    // a non-Pro studio is redirected out (defense-in-depth alongside the endpoint filter and the absent feed
    // cell). Routed through the client so the read runs in a fresh child scope, never the circuit DbContext.
    //
    // D52-X66 (#12216): with Release.Platform.ProLimits on the shop is open to every studio and limited by product count instead, so this answers
    // «may the studio use the shop» — true for all — and the name is the old one only because every page asks it by that name.
    Task<bool> IsProAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The studio's products on sale against its free-plan limit; null while the limits are off (nothing is counted then).
    Task<ShopProductQuotaReading?> GetProductQuotaAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<ShopProductQuotaReading?>(null);

    Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);

    // The «Замовлення» cell's read (#2520): every order placed in [from, to], any status, with the client
    // NAMED. Shop owns a ClientId and never a name — CRM owns names — so the two reads are composed in the
    // Web layer, not joined inside either module (#1904).
    Task<IReadOnlyList<TenantOrderView>> GetOrdersInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // The «Товари» cell's read (#2512): the tenant's whole catalogue, unpaged. A product has no timestamp,
    // so there is no window to bound the cell — the catalogue itself is the bound (page-canon §6).
    Task<IReadOnlyList<ProductDto>> GetAllProductsAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken);
    Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken);
    Task<ProductDto> SetProductImageAsync(TenantId tenantId, Guid productId, string contentType, Stream stream, CancellationToken cancellationToken);
    Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken);
    Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken);

    // #7602 (DEC-329 S6) — «Немає в наявності» / «Є в наявності»: only the availability changes, either way. Default throws so a fake of this interface needs no stub.
    Task<ProductDto> SetProductAvailabilityAsync(TenantId tenantId, Guid productId, bool isAvailable, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken);
    Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken);
    Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken);
    Task<OrderDto> IssueOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken);
    Task<ProductDto> SetLowStockThresholdAsync(TenantId tenantId, Guid productId, int? threshold, CancellationToken cancellationToken);
}
