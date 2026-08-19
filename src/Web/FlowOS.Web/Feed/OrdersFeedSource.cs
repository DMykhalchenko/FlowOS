// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Shop;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Замовлення» (#2520, epic #2473) — the studio's shop orders, replacing the retired /admin/shop/orders
// screen. A WINDOW over every status: status is what places a row (pending above «зараз», confirmed and
// cancelled below), so filtering by it here would throw away the fact the cell is built on.
internal sealed class OrdersFeedSource
{
    private readonly IShopAdminClient _shop;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public OrdersFeedSource(IShopAdminClient shop, IStringLocalizer<PublicResource> localizer)
    {
        _shop = shop;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var orders = await _shop
            .GetOrdersInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        return orders
            .Select(o => (IEventFeedItem)new OrderFeedItem(
                o,
                Summary(o),
                LocalizeStatus(o.Status),
                o.ClientDisplayName ?? _localizer["Achievement.UnknownClient"].Value))
            .ToList();
    }

    // The row's subject is WHAT was ordered. One item names itself; several are counted, and the sheet
    // carries the full list — an order row that says only "Client · ₴900" hides what was actually bought.
    private string Summary(TenantOrderView order)
    {
        if (order.LineItems.Count == 0)
            return _localizer["Order.Empty"].Value;

        return order.LineItems.Count == 1
            ? $"{order.LineItems[0].ProductName} ×{order.LineItems[0].Quantity}"
            : _localizer["Order.ItemCount", order.LineItems.Count].Value;
    }

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"OrderStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
