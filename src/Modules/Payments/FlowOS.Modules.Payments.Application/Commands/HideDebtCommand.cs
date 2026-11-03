// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #9386 — the host's «Прибрати» on a debt (board DebtDetail): the order leaves «Оплати → Потребує дії» WITHOUT a payment being recorded and WITHOUT the debt going away — the
// order still owes the money (that is «Скасувати борг», DismissUnpaidOrderCommand). The tenant comes from the signed-in session and the acting party must be the order's payee
// (INV-PAY-040); another studio's host reaches nothing («order not found»).
public sealed record HideDebtCommand(TenantId TenantId, ConnectionOwner ActingParty, OrderId OrderId);

public sealed class HideDebtHandler
{
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _clock;

    public HideDebtHandler(IOrderRepository orders, TimeProvider clock)
    {
        _orders = orders;
        _clock = clock;
    }

    public async Task HandleAsync(HideDebtCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);

        order.EnsureActedOnBy(command.ActingParty);
        order.HideFromHostList(_clock.GetUtcNow());

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
