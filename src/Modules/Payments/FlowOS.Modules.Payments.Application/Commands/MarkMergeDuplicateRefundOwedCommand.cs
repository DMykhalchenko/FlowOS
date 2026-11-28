// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #7486 layer 8d — «Повернути одну» on a booking a client merge left paid twice. The order holds two settled rows; the one settled LATER is the duplicate's (owner 20.11), and it is
// marked RefundOwed so the host's ordinary refund step (SettleRefundCommand: the provider for a card, cash for cash) can pay it back. Operates on the ORDER because the host names the double
// payment, not a row; idempotent — a second press finds the row already owed and returns it, so a double tap or a redelivery marks nothing twice.
public sealed record MarkMergeDuplicateRefundOwedCommand(TenantId TenantId, ConnectionOwner ActingParty, OrderId OrderId, DateTimeOffset Now);

public sealed class MarkMergeDuplicateRefundOwedHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;

    public MarkMergeDuplicateRefundOwedHandler(IPaymentRepository payments, IOrderRepository orders)
    {
        _payments = payments;
        _orders = orders;
    }

    public async Task<Payment> HandleAsync(MarkMergeDuplicateRefundOwedCommand command, CancellationToken cancellationToken)
    {
        // The same advisory lock as RecordRefundHandler: two presses, or a press and a recorded return, decide over one ledger.
        await _orders.LockOrderAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);

        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);

        order.EnsureActedOnBy(command.ActingParty);

        var settlements = await _payments.GetByOrderAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);

        var alreadyOwed = settlements.FirstOrDefault(p => p.Status is PaymentStatus.RefundOwed && p.RefundReason == RefundOwedReason.MergeDuplicate);
        if (alreadyOwed is not null)
            return alreadyOwed;

        if (order.OutstandingKopecks(settlements.Select(SettlementLine.From)) >= 0)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotOverSettled);

        var duplicate = settlements
            .Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted)
            .Where(p => !RefundLedger.IsFullyRefunded(p, settlements))
            .OrderByDescending(SettledAt)
            .FirstOrDefault()
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotOverSettled);

        duplicate.MarkRefundOwed(RefundOwedReason.MergeDuplicate, command.Now);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return duplicate;
    }

    /// <summary>When the money arrived: a host-accepted payment at its acceptance, a provider's at its completion.</summary>
    public static DateTimeOffset SettledAt(Payment payment) => payment.AcceptedAt ?? payment.CompletedAt ?? payment.CreatedAt;
}
