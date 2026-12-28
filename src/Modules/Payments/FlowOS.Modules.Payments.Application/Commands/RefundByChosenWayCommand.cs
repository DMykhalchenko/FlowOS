// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-260 D23-O2 — the host's «Повернути» of a refund-owed payment, by the way the studio chose. A cash refund is
// recorded without a provider call (the money is handed back at the desk); anything else, and any cash refund the
// facts cannot honour, goes the same way as the charge through SettleRefundHandler with the reason in the result.
// A payment the host took by hand never went through a provider, so under either setting it is recorded the same way.
public sealed record RefundByChosenWayCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentId OriginalPaymentId,
    // Null = the original row's full remaining refundable amount.
    long? AmountKopecks,
    string Reason,
    string ActorId);

// ReturnedKopecks — what went back on this press, zero while the provider has refused or not answered. A refund by hand is written on the original row, whose own amount stays the whole payment (#11670).
public sealed record RefundByChosenWayResult(Payment Refund, RefundDestination Way, string? FallbackReason, long ReturnedKopecks);

public sealed class RefundByChosenWayHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ITenantPaymentPolicyRepository _policies;
    private readonly SettleRefundHandler _settleRefund;
    private readonly TimeProvider _clock;
    private readonly ILogger<RefundByChosenWayHandler>? _logger;

    public RefundByChosenWayHandler(
        IPaymentRepository payments, IOrderRepository orders, ITenantPaymentPolicyRepository policies, SettleRefundHandler settleRefund, TimeProvider clock,
        ILogger<RefundByChosenWayHandler>? logger = null)
    {
        _logger = logger;
        _payments = payments;
        _orders = orders;
        _policies = policies;
        _settleRefund = settleRefund;
        _clock = clock;
    }

    public async Task<RefundByChosenWayResult> HandleAsync(RefundByChosenWayCommand command, CancellationToken cancellationToken)
    {
        // #12069 — the order's lock, before the first tracked read, as SettleRefundHandler takes it: a refund by hand and «Зарахувати» of the same
        // row take turns, so neither decides on a row the other is about to change. A provider refund below takes the same lock again (it is
        // re-entrant within the unit of work) and its Pending attempt's save releases it; a refund by hand releases it with its own save.
        var orderId = await _payments.FindOrderIdAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");
        await _orders.LockOrderAsync(command.TenantId, orderId, cancellationToken).ConfigureAwait(false);

        try
        {
            return await RefundAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A refusal comes before any save or after the last one of its branch, so nothing is half-written: the lock and the unit's reads go.
            await _orders.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<RefundByChosenWayResult> RefundAsync(RefundByChosenWayCommand command, CancellationToken cancellationToken)
    {
        var original = await _payments.FindAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        var order = await _orders.FindAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);

        // #11704 — «Куди повертаємо» and «готівку приймаємо» are the studio's settings for the studio's own money: a practitioner payee's refund goes the same way as the charge.
        var policy = order.Payee.Kind == ConnectionOwnerKind.Studio
            ? await _policies.FindByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            : null;
        var chosen = policy?.RefundDestination ?? RefundDestination.SameWay;
        var cashAccepted = policy?.CashAccepted ?? true;

        var settlements = await _payments.GetByOrderAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements);
        var amount = command.AmountKopecks ?? original.RefundDueKopecks - alreadyRefunded;

        // #11684 — a row already owed back with nothing left of it (the cancellation handlers used to make one of a charge returned in full) is CLOSED, not refused: no sum is
        // returned, and the host's «Потребує дії» item has to be able to end. A sum above what is left, or a return of 0 asked for by name, is refused as SettleRefundHandler does.
        var remainder = original.RefundDueKopecks - alreadyRefunded;
        if (remainder <= 0 && command.AmountKopecks is null && original.Status is PaymentStatus.RefundOwed)
        {
            order.EnsureActedOnBy(command.ActingParty);
            if (settlements.Any(p => p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Pending))
                throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAlreadyPending);

            await RefundAttestation.AttestAsync(
                _payments, original, settlements, command.Reason, command.ActorId, original.AcceptedMethod ?? CashReference, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            if (!await _payments.TrySaveConcurrentlyAsync(original, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);

            return new RefundByChosenWayResult(original, RefundDestination.SameWay, null, 0);
        }

        if (amount <= 0 || amount > remainder)
            throw new InvalidOperationException("payment.refund_amount_invalid");

        var wholePayment = alreadyRefunded == 0 && amount == original.ReceivedKopecks;

        var way = RefundWay.Resolve(chosen, cashAccepted, wholePayment);

        // #11619 — accepted by hand (cash, a terminal of the host's own, a transfer), whatever provider the row was first meant for: there is no rail to send it back on.
        var takenByHand = original.AcceptedAt is not null && original.Kind is SettlementKind.Charge or SettlementKind.Cash;

        // #10905 — which way a refund goes is decided here from the studio's policy and the ledger; when a cash refund falls back to the charge's own
        // rail, the reason is the answer to «why did it not go the way I chose».
        _logger?.LogInformation(
            "Refund of payment {OriginalPaymentId} (order {OrderId}, tenant {TenantId}) asked by {ActorId}: studio chose {Chosen} (cash accepted {CashAccepted}), whole payment {WholePayment}, taken by hand {TakenByHand}, resolved to {Way}{Fallback}.",
            original.Id, original.OrderId, command.TenantId.Value, command.ActorId, chosen, cashAccepted, wholePayment, takenByHand, way.Way,
            way.FallbackReason is null ? string.Empty : $" (fallback: {way.FallbackReason})");
        if (way.Way is not RefundDestination.Cash && !takenByHand)
        {
            var refund = await _settleRefund.HandleAsync(
                new SettleRefundCommand(command.TenantId, command.ActingParty, command.OriginalPaymentId, command.AmountKopecks, command.Reason),
                cancellationToken).ConfigureAwait(false);
            var returned = refund.Status is PaymentStatus.Completed ? refund.AmountKopecks : 0;
            return new RefundByChosenWayResult(refund, RefundDestination.SameWay, way.FallbackReason, returned);
        }

        // The same guards SettleRefundHandler applies before it writes anything: only the payee, only an owed refund.
        order.EnsureActedOnBy(command.ActingParty);

        if (original.Status is not PaymentStatus.RefundOwed)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundRequiresRefundOwed);

        // #10905 (audit B, H2) — the same guard SettleRefundHandler applies: a provider refund attempt still Pending (outcome Unknown) may yet be
        // confirmed by the reconciler, so recording the cash as handed back now would pay the customer twice.
        if (settlements.Any(p => p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Pending))
        {
            _logger?.LogWarning(
                "Cash refund of payment {OriginalPaymentId} (order {OrderId}, tenant {TenantId}) refused: a provider refund attempt is still Pending on the order.",
                original.Id, original.OrderId, command.TenantId.Value);
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAlreadyPending);
        }

        // The attestation covers the whole row: a part of a payment taken by hand cannot be written down.
        if (takenByHand && amount != original.RefundDueKopecks - alreadyRefunded)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAmountInvalid);

        // Going back the way it came, a hand-taken payment names that way; a cash refund the studio chose names cash.
        var reference = way.Way is RefundDestination.Cash ? CashReference : original.AcceptedMethod ?? CashReference;
        await RefundAttestation.AttestAsync(_payments, original, settlements, command.Reason, command.ActorId, reference, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);

        if (!await _payments.TrySaveConcurrentlyAsync(original, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);

        _logger?.LogInformation(
            "Refund by hand ({Reference}) recorded for payment {OriginalPaymentId} (order {OrderId}, tenant {TenantId}) by {ActorId}: {Amount} kopecks ({Reason}).",
            reference, original.Id, original.OrderId, command.TenantId.Value, command.ActorId, amount, command.Reason);

        // A hand-taken transfer or terminal payment went back its own way, so the result does not name cash for it; the row is the record in both cases.
        return reference == CashReference
            ? new RefundByChosenWayResult(original, RefundDestination.Cash, null, amount)
            : new RefundByChosenWayResult(original, RefundDestination.SameWay, way.FallbackReason, amount);
    }

    // The attestation needs a reference; for money handed back at the desk there is no provider's one.
    private const string CashReference = "cash";
}
