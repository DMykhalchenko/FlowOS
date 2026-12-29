// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using FlowOS.Web.Shop;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Замовлення» (#2520, epic #2473) — the studio's shop orders, replacing the retired /admin/shop/orders
// screen. A WINDOW over every status, with no filter by it. Today a shop order is Confirmed the moment it is placed
// (nothing makes one Pending), so the cell reads as HISTORY: every row sits below «зараз», newest first. The cell
// promises no «pending, awaiting payment» axis; that arrives with the payment of shop orders (ADR-0017, its own
// Feature). The sort below still lifts a Pending row above the rest — dormant until such an order can exist.
internal sealed class OrdersFeedSource
{
    private readonly IShopAdminClient _shop;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;

    public OrdersFeedSource(IShopAdminClient shop, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar)
    {
        _shop = shop;
        _localizer = localizer;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var orders = await _shop
            .GetOrdersInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        var faces = await _personAvatar
            .GetManyAsync(
                [.. orders.Where(o => o.ClientActorId.HasValue).Select(o => new PlatformActorId(o.ClientActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return orders
            .Select(o => (IEventFeedItem)new OrderFeedItem(
                o,
                Summary(o),
                LocalizeStatus(o.Status),
                string.IsNullOrWhiteSpace(o.ClientDisplayName) ? _localizer["Achievement.UnknownClient"].Value : o.ClientDisplayName,
                o.ClientActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null))
            .ToList();
    }

    // The row's subject is WHAT was ordered. One item names itself; several are counted, and the sheet
    // carries the full list — an order row that says only "Client · ₴900" hides what was actually bought.
    private string Summary(TenantOrderView order)
    {
        if (order.LineItems.Count == 0)
            return _localizer["Order.Empty"].Value;

        if (order.LineItems.Count > 1)
            return _localizer["Order.ItemCount", order.LineItems.Count].Value;

        var line = order.LineItems[0];
        return line.Quantity == 1 ? line.ProductName : $"{line.ProductName} ×{line.Quantity}";
    }

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"OrderStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
