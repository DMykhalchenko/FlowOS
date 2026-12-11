// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Domain.ValueObjects;

using FlowOS.Modules.CRM.Application.Queries;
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

    public async Task<bool> IsProAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        if (scope.ServiceProvider.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.PlatformProLimits))
            return true;

        return await scope.ServiceProvider.GetRequiredService<IProEntitlementQuery>().IsProAsync(tenantId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ShopProductQuotaReading?> GetProductQuotaAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var quota = scope.ServiceProvider.GetRequiredService<ShopProductQuota>();
        return quota.LimitsOn ? await quota.ReadAsync(tenantId, cancellationToken).ConfigureAwait(false) : null;
    }

    public Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => InScopeAsync<GetTenantProductsQueryHandler, PagedResult<ProductDto>>(
            h => h.HandleAsync(new GetTenantProductsQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken));

    public Task<IReadOnlyList<ProductDto>> GetAllProductsAsync(TenantId tenantId, CancellationToken cancellationToken)
        => InScopeAsync<GetAllTenantProductsQueryHandler, IReadOnlyList<ProductDto>>(
            h => h.HandleAsync(new GetAllTenantProductsQuery(tenantId), cancellationToken));

    public async Task<IReadOnlyList<TenantOrderView>> GetOrdersInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var orders = await scope.ServiceProvider
            .GetRequiredService<GetTenantOrdersInWindowQueryHandler>()
            .HandleAsync(new GetTenantOrdersInWindowQuery(tenantId, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (orders.Count == 0) return [];

        // One CRM read for the whole window — never one per row.
        var clients = await scope.ServiceProvider
            .GetRequiredService<GetClientsByIdsQueryHandler>()
            .HandleAsync(new GetClientsByIdsQuery(tenantId, [.. orders.Select(o => o.ClientId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var namesById = clients.ToDictionary(c => c.Id, c => $"{c.FirstName} {c.LastName}".Trim());
        var actorIdsById = clients.ToDictionary(c => c.Id, c => c.LinkedActorId);

        return orders
            .Select(o => new TenantOrderView(
                o.Id, o.ClientId, namesById.GetValueOrDefault(o.ClientId),
                o.Status, o.TotalKopecks, o.PlacedAt, o.LineItems,
                actorIdsById.GetValueOrDefault(o.ClientId), o.IssuedAt, o.CancelledAt))
            .ToList();
    }

    public Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        => InScopeAsync<GetProductForEditHandler, ProductDto?>(
            h => h.HandleAsync(new GetProductForEditQuery(tenantId, new ProductId(productId)), cancellationToken));

    public Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        => InScopeAsync<CreateProductHandler, ProductDto>(
            h => h.HandleAsync(new CreateProductCommand(tenantId, name, category, priceKopecks, stock, isAvailable), cancellationToken));

    // #2857 — the UI's door to the product-image backend that already existed (the endpoint,
    // SetProductImageCommand/Handler, and ProductDto.ImageRef were built and unit-tested, but nothing
    // reached them). Mirrors the tenant photo upload in HostCalendarClient/ShopEndpoints: buffer the
    // stream, upload it tenant-scoped via MediaUploadService, then set the resulting MediaRef on the
    // product. Resolves BOTH services from ONE fresh child scope (ADR-0014) rather than constructor-
    // injecting the circuit-scoped DbContext they hang off.
    public async Task<ProductDto> SetProductImageAsync(
        TenantId tenantId, Guid productId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();
        var handler = scope.ServiceProvider.GetRequiredService<SetProductImageHandler>();

        var image = await uploads
            .UploadAsync(new MediaContent(buffer.ToArray(), contentType), MediaScope.ForTenant(tenantId), cancellationToken)
            .ConfigureAwait(false);
        return await handler
            .HandleAsync(new SetProductImageCommand(tenantId, new ProductId(productId), image), cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        => InScopeAsync<UpdateProductHandler, ProductDto>(
            h => h.HandleAsync(new UpdateProductCommand(tenantId, new ProductId(productId), name, category, priceKopecks, stock, isAvailable), cancellationToken));

    public Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        => InScopeAsync<DiscontinueProductHandler, ProductDto>(
            h => h.HandleAsync(new DiscontinueProductCommand(tenantId, new ProductId(productId)), cancellationToken));

    public Task<ProductDto> SetProductAvailabilityAsync(TenantId tenantId, Guid productId, bool isAvailable, CancellationToken cancellationToken)
        => InScopeAsync<SetProductAvailabilityHandler, ProductDto>(
            h => h.HandleAsync(new SetProductAvailabilityCommand(tenantId, new ProductId(productId), isAvailable), cancellationToken));

    public Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
        => InScopeAsync<GetTenantOrdersQueryHandler, PagedResult<OrderDto>>(
            h => h.HandleAsync(new GetTenantOrdersQuery(tenantId, PageRequest.Of(page, pageSize)), cancellationToken));

    public Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken)
        => InScopeAsync<PlaceOrderHandler, OrderDto>(
            h => h.HandleAsync(new PlaceOrderCommand(tenantId, new ShopClientId(clientId), items), cancellationToken));

    public Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
        => InScopeAsync<CancelOrderHandler, OrderDto>(
            h => h.HandleAsync(new CancelOrderCommand(tenantId, new OrderId(orderId)), cancellationToken));

    public Task<OrderDto> IssueOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
        => InScopeAsync<IssueOrderHandler, OrderDto>(
            h => h.HandleAsync(new IssueOrderCommand(tenantId, new OrderId(orderId)), cancellationToken));

    public Task<ProductDto> SetLowStockThresholdAsync(TenantId tenantId, Guid productId, int? threshold, CancellationToken cancellationToken)
        => InScopeAsync<SetLowStockThresholdHandler, ProductDto>(
            h => h.HandleAsync(new SetLowStockThresholdCommand(tenantId, new ProductId(productId), threshold), cancellationToken));
}
