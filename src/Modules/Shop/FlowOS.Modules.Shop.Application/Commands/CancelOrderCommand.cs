// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record CancelOrderCommand(TenantId TenantId, OrderId OrderId);

public sealed class CancelOrderHandler
{
    private readonly IOrderRepository _orders;
    private readonly IProductRepository _products;
    public CancelOrderHandler(IOrderRepository orders, IProductRepository products)
    {
        _orders = orders; _products = products;
    }

    public async Task<OrderDto> HandleAsync(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.order_not_found");

        // #9392 — already cancelled: its stock went back with that cancellation. The sweep works from a list it read earlier and can arrive second.
        if (order.Status == OrderStatus.Cancelled)
            return OrderDto.From(order);

        order.Cancel(DateTimeOffset.UtcNow);

        // Restore stock for each line item.
        foreach (var line in order.LineItems)
        {
            var product = await _products.FindAsync(line.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false);
            product?.ReleaseStock(line.Quantity);
        }

        // #12073 — the cancellation and the stock given back commit in one save; an issue of the same order that won the race refuses it.
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return OrderDto.From(order);
    }
}
