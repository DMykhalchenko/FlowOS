// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record OrderItemRequest(Guid ProductId, int Quantity);

public sealed record PlaceOrderCommand(TenantId TenantId, ShopClientId ClientId, IReadOnlyList<OrderItemRequest> Items);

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
        var order = Order.Place(command.TenantId, command.ClientId, lineItems, DateTimeOffset.UtcNow);
        await _orders.AddAsync(order, cancellationToken).ConfigureAwait(false);
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return OrderDto.From(order);
    }
}
