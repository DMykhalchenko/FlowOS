// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record IssueOrderCommand(TenantId TenantId, OrderId OrderId);

public sealed class IssueOrderHandler
{
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _time;

    public IssueOrderHandler(IOrderRepository orders, TimeProvider time)
    {
        _orders = orders; _time = time;
    }

    public async Task<OrderDto> HandleAsync(IssueOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.order_not_found");

        order.Issue(_time.GetUtcNow());

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return OrderDto.From(order);
    }
}
