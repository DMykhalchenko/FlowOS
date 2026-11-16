// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-260 D23-O2 — the host's «Повернути» of a refund-owed payment, by the way the studio chose. A cash refund is
// recorded without a provider call (the money is handed back at the desk); anything else, and any cash refund the
// facts cannot honour, goes the same way as the charge through SettleRefundHandler with the reason in the result.
public sealed record RefundByChosenWayCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentId OriginalPaymentId,
    // Null = the original row's full remaining refundable amount.
    long? AmountKopecks,
    string Reason,
    string ActorId);

public sealed record RefundByChosenWayResult(Payment Refund, RefundDestination Way, string? FallbackReason);

public sealed class RefundByChosenWayHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ITenantPaymentPolicyRepository _policies;
    private readonly SettleRefundHandler _settleRefund;
    private readonly TimeProvider _clock;

    public RefundByChosenWayHandler(
        IPaymentRepository payments, IOrderRepository orders, ITenantPaymentPolicyRepository policies, SettleRefundHandler settleRefund, TimeProvider clock)
    {
        _payments = payments;
        _orders = orders;
        _policies = policies;
        _settleRefund = settleRefund;
        _clock = clock;
    }

    public async Task<RefundByChosenWayResult> HandleAsync(RefundByChosenWayCommand command, CancellationToken cancellationToken)
    {
        var original = await _payments.FindAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        var policy = await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        var chosen = policy?.RefundDestination ?? RefundDestination.SameWay;
        var cashAccepted = policy?.CashAccepted ?? true;

        var settlements = await _payments.GetByOrderAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements);
        var amount = command.AmountKopecks ?? original.AmountKopecks - alreadyRefunded;
        var wholePayment = alreadyRefunded == 0 && amount == original.AmountKopecks;

        var way = RefundWay.Resolve(chosen, cashAccepted, wholePayment);
        if (way.Way is not RefundDestination.Cash)
        {
            var refund = await _settleRefund.HandleAsync(
                new SettleRefundCommand(command.TenantId, command.ActingParty, command.OriginalPaymentId, command.AmountKopecks, command.Reason),
                cancellationToken).ConfigureAwait(false);
            return new RefundByChosenWayResult(refund, RefundDestination.SameWay, way.FallbackReason);
        }

        // The same guards SettleRefundHandler applies before it writes anything: only the payee, only an owed refund.
        var order = await _orders.FindAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);
        order.EnsureActedOnBy(command.ActingParty);

        if (original.Status is not PaymentStatus.RefundOwed)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundRequiresRefundOwed);

        original.MarkRefundedManually(command.Reason, command.ActorId, CashReference, _clock.GetUtcNow());

        if (!await _payments.TrySaveConcurrentlyAsync(original, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);

        return new RefundByChosenWayResult(original, RefundDestination.Cash, null);
    }

    // The attestation needs a reference; for cash handed over at the desk there is no provider's one.
    private const string CashReference = "cash";
}
