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
            .UploadAsync(new MediaContent(buffer.ToArray(), contentType), MediaScope.ForPublicTenant(tenantId), cancellationToken)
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

    public async Task<OrderDto> IssueOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        // #9392 — a card taken at the desk a moment ago: the order is paid, its confirmation is still in the outbox.
        await FlowOS.Web.Payments.ShopOrderPaidConfirmation.ConfirmIfPaidAsync(scope.ServiceProvider, tenantId, orderId, cancellationToken).ConfigureAwait(false);
        return await scope.ServiceProvider.GetRequiredService<IssueOrderHandler>()
            .HandleAsync(new IssueOrderCommand(tenantId, new OrderId(orderId)), cancellationToken).ConfigureAwait(false);
    }

    public Task<ProductDto> SetLowStockThresholdAsync(TenantId tenantId, Guid productId, int? threshold, CancellationToken cancellationToken)
        => InScopeAsync<SetLowStockThresholdHandler, ProductDto>(
            h => h.HandleAsync(new SetLowStockThresholdCommand(tenantId, new ProductId(productId), threshold), cancellationToken));
}
