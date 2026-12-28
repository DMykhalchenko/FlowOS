// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record ConfirmOrderCommand(TenantId TenantId, OrderId OrderId);

public sealed class ConfirmOrderHandler
{
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _time;

    public ConfirmOrderHandler(IOrderRepository orders, TimeProvider time)
    {
        _orders = orders; _time = time;
    }

    public async Task HandleAsync(ConfirmOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return;

        order.Confirm(_time.GetUtcNow());
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
