// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5797 — the retroactive half of #5739: an order provisioned before that fix shipped has no
// ClientDisplayName and nothing re-derives it, because Order.Create is its only writer. Payments cannot
// resolve the name itself (it must not reference CRM), so the Web layer resolves it and calls this
// command lazily from the same read path that renders the debt-detail header — the same shape as CRM's
// own BackfillClientPhoneCommand.
public sealed record BackfillOrderClientDisplayNameCommand(TenantId TenantId, OrderId OrderId, string ClientDisplayName);

public sealed class BackfillOrderClientDisplayNameHandler
{
    private readonly IOrderRepository _orders;

    public BackfillOrderClientDisplayNameHandler(IOrderRepository orders) => _orders = orders;

    public async Task HandleAsync(BackfillOrderClientDisplayNameCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null) return;

        order.BackfillClientDisplayName(command.ClientDisplayName);
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
