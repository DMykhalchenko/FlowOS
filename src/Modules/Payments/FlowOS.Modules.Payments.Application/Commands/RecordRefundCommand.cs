// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5883 — the host returns an over-settled order's excess and records that it was returned. It operates on
// the ORDER, not on a payment: an over-settled order is not backed by any payment in RefundOwed (the excess
// is two independently completed settlements), so SettleRefundCommand has nothing to act on, and the amount
// to return is a fact about the order's ledger (-OutstandingKopecks), not about one row.
//
// No provider call. The money is returned away from FlowOS — cash at the studio, a transfer from the
// studio's own account — and this only records it, as RecordOfflinePayment records cash received. The
// provider-refund path for an over-settled order is a separate decision: an acquiring payout is one lump
// sum with no per-payment breakdown, so a refund before and after the payout are different cases.
public sealed record RecordRefundCommand(
    TenantId TenantId,
    OrderId OrderId,
    long AmountKopecks,
    string Reason,
    string ActorId);

public sealed class RecordRefundHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;

    public RecordRefundHandler(IPaymentRepository payments, IOrderRepository orders)
    {
        _payments = payments;
        _orders = orders;
    }

    public async Task<Payment> HandleAsync(RecordRefundCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);

        var settlements = await _payments.GetByOrderAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);

        // The excess is derived from the ledger every time, never stored — so a refund recorded a moment
        // ago has already shrunk it, and a second identical call is refused rather than paid twice.
        var overSettled = -order.OutstandingKopecks(settlements.Select(SettlementLine.From));
        if (overSettled <= 0)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotOverSettled);

        if (command.AmountKopecks <= 0 || command.AmountKopecks > overSettled)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAmountInvalid);

        // The refund names the charge it reverses. Pick one that can still cover the amount, so a refund is
        // never larger than the row it points at; the newest such row is the likeliest duplicate.
        var original = settlements
            .Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash
                        && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefault(p => p.AmountKopecks - RefundLedger.AlreadyRefunded(p, settlements) >= command.AmountKopecks)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAmountInvalid);

        var refund = Payment.CreateRecordedRefund(command.TenantId, command.OrderId, original, command.AmountKopecks,
            $"{original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", command.Reason, command.ActorId, DateTimeOffset.UtcNow);

        await _payments.AddAsync(refund, cancellationToken).ConfigureAwait(false);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return refund;
    }
}
