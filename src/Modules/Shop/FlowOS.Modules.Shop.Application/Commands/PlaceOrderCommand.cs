// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record OrderItemRequest(Guid ProductId, int Quantity);

/// <param name="OrderId">The order as the caller named it before sending (#14019): sent again after a lost answer, it is the order already placed and takes no more stock.</param>
public sealed record PlaceOrderCommand(TenantId TenantId, ShopClientId ClientId, IReadOnlyList<OrderItemRequest> Items, OrderId? OrderId = null);

public sealed class PlaceOrderHandler
{
    private readonly IProductRepository _products;
    private readonly IOrderRepository _orders;
    public PlaceOrderHandler(IProductRepository products, IOrderRepository orders)
    {
        _products = products; _orders = orders;
    }

    public async Task<OrderDto> HandleAsync(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        if (command.OrderId is { } named && await _orders.FindAsync(named, command.TenantId, cancellationToken).ConfigureAwait(false) is { } placed)
            return placed.ClientId == command.ClientId ? OrderDto.From(placed) : throw new InvalidOperationException("shop.concurrent_change");

        var lineItems = new List<OrderLineItem>();

        foreach (var item in command.Items)
        {
            var product = await _products.FindAsync(new ProductId(item.ProductId), command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("shop.product_not_found");

            product.ReserveStock(item.Quantity);
            lineItems.Add(new OrderLineItem(product.Id, product.Name, item.Quantity, product.PriceKopecks));
        }

        // #12073 — the stock taken and the order placed commit in ONE save (both repositories share the module's unit of work), so a failure
        // cannot leave stock taken for an order that was never written; a concurrent order for the same unit loses on the row version.
        var order = Order.Place(command.TenantId, command.ClientId, lineItems, DateTimeOffset.UtcNow, command.OrderId);
        await _orders.AddAsync(order, cancellationToken).ConfigureAwait(false);
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return OrderDto.From(order);
    }
}
