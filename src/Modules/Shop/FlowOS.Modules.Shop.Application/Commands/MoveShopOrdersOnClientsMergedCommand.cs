// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record MoveShopOrdersOnClientsMergedCommand(TenantId TenantId, ShopClientId SurvivorClientId, ShopClientId RetiredClientId);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every shop order of the retired client moves onto the survivor.
// Nothing about an order but its buyer changes and no unique index on a client exists to conflict. Re-runnable: it reads the retired
// client's orders fresh, so a redelivery finds nothing left. Returns how many orders moved.
public sealed class MoveShopOrdersOnClientsMergedHandler
{
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _clock;

    public MoveShopOrdersOnClientsMergedHandler(IOrderRepository orders, TimeProvider clock)
    {
        _orders = orders;
        _clock = clock;
    }

    public async Task<int> HandleAsync(MoveShopOrdersOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var orders = await _orders.GetByClientAsync(command.TenantId, command.RetiredClientId, cancellationToken).ConfigureAwait(false);
        if (orders.Count == 0)
            return 0;

        var now = _clock.GetUtcNow();
        foreach (var order in orders)
            order.MoveToClient(command.SurvivorClientId, now);

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return orders.Count;
    }
}
