// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Shop;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Товари» (#2512, epic #2473) — the studio's shop catalogue, replacing the retired /admin/shop/products
// screen. The cell has NO time axis (a product carries no timestamp), so it takes no window: the catalogue
// itself is what bounds it, and the feed's own search filters the whole loaded set — honest precisely
// because the whole set is loaded (page-canon §6).
internal sealed class ProductsFeedSource
{
    private readonly IShopAdminClient _shop;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public ProductsFeedSource(IShopAdminClient shop, IStringLocalizer<PublicResource> localizer)
    {
        _shop = shop;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var products = await _shop.GetAllProductsAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return products
            .Select(p => (IEventFeedItem)new ProductFeedItem(p, Availability(p.IsAvailable, p.StockCount)))
            .ToList();
    }

    // The retired row said "N in stock · available/unavailable". Out of stock is not the same as withdrawn,
    // and an operator acts differently on each, so they read differently rather than collapsing into one
    // "unavailable".
    private string Availability(bool isAvailable, int stock)
    {
        if (!isAvailable) return _localizer["Product.Unavailable"];
        return stock <= 0
            ? _localizer["Product.OutOfStock"]
            : _localizer["Product.InStock", stock];
    }
}
