// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

// #5057 — the monobank half of the per-rail refund seam. #5054 made SettleRefundHandler dispatch by the
// rail that took the money and refuse a rail with no implementation; this is the implementation that was
// missing, so a monobank charge stopped answering payment.refund_provider_unsupported and started being
// refunded.
//
// Goes through IMonobankApiClient rather than owning an HttpClient, unlike LiqPayRefundProvider: the
// monobank client already exists (checkout, the invoice sweep) and both calls this needs are on it. That
// also keeps the ПРРО/items question in ONE place — see CancelInvoiceAsync.
public sealed class MonobankRefundProvider : IRefundProvider
{
    private readonly IMonobankApiClient _api;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;

    public MonobankRefundProvider(IMonobankApiClient api, IPaymentProviderCredentialResolver credentialResolver)
    {
        _api = api;
        _credentialResolver = credentialResolver;
    }

    public PaymentProvider Provider => PaymentProvider.Monobank;

    public async Task<RefundResult> RefundAsync(
        RefundReference reference, long amountKopecks, CancellationToken cancellationToken)
    {
        // NOT ConfirmedRejected-by-accident and not Unknown either: nothing was sent, so this is the one
        // shape of "rejected" that is a measurement rather than a guess — the request provably never left
        // this process. Saying Unknown here would leave a Pending row the sweep can never resolve (it has
        // no invoice id either), which holds the order's single uq_payments_pending_refund slot until the
        // stale-pending reaper expires it — a refund silently not happening. Rejected is visible, frees
        // the slot, and lets the host retry or refund by hand.
        //
        // Reachable how: a Monobank-rail charge with no MonobankInvoiceId. MarkCompletedByMonobank cannot
        // produce one, so it means the row was settled off the monobank path, and that is exactly the case
        // that must not be sent to /invoice/cancel with our own order reference in the invoice id's place.
        if (string.IsNullOrWhiteSpace(reference.ChargeProviderReference))
            return new RefundResult(RefundOutcome.ConfirmedRejected, "monobank.invoice_reference_missing");

        var credential = await _credentialResolver
            .ResolveAsync(reference.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);

        // extRef is THIS attempt's reference, so the cancellation is findable in the invoice's cancelList
        // afterwards. The invoice id names the charge; only extRef names the attempt.
        var result = await _api
            .CancelInvoiceAsync(reference.ChargeProviderReference, reference.AttemptRef, amountKopecks,
                credential.PlaintextCredential, cancellationToken)
            .ConfigureAwait(false);

        // Null is inconclusive, never a refusal (the port says so): the cancel may have executed. Unknown
        // sends it to the reconciliation sweep, which is the only thing that can tell those apart.
        if (result is null)
            return new RefundResult(RefundOutcome.Unknown);

        // #11291 — a definite refusal with a reason the host can act on: the acquiring balance cannot cover the refund.
        return result.ErrorCode == "1001"
            ? new RefundResult(RefundOutcome.ConfirmedRejected, MonobankCancelStatus.InsufficientFundsCode)
            : MonobankCancelStatus.Read(result.Status);
    }

    public async Task<RefundResult> CheckStatusAsync(RefundReference reference, CancellationToken cancellationToken)
    {
        // The mirror image of RefundAsync's answer to the same missing field, and the asymmetry is the
        // point. There, nothing had been sent; HERE a cancel was already dispatched (that is why the row
        // is Pending), and we merely cannot ask about it. Answering ConfirmedRejected would settle a
        // refund that may well have landed as "refused", and a host reading that refunds it again.
        if (string.IsNullOrWhiteSpace(reference.ChargeProviderReference))
            return new RefundResult(RefundOutcome.Unknown);

        var credential = await _credentialResolver
            .ResolveAsync(reference.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);

        var status = await _api
            .GetInvoiceStatusAsync(reference.ChargeProviderReference, credential.PlaintextCredential, cancellationToken)
            .ConfigureAwait(false);

        if (status is null)
            return new RefundResult(RefundOutcome.Unknown);

        // Monobank reports every cancellation of an invoice in one list, so the invoice's OWN status says
        // nothing about this refund — a fully refunded invoice still reads "success". Correlating by
        // extRef is what keeps two refunds of one invoice apart; matching by position or by amount would
        // resolve a partial refund against its sibling's outcome.
        var entry = status.CancelList?.FirstOrDefault(c => c.ExtRef == reference.AttemptRef);

        // No entry yet is NOT "no such refund". Monobank lists a cancellation once it has one to list, and
        // this sweep runs minutes after dispatch; an absent entry also covers a cancel that never reached
        // them. Both mean ask again — and if it truly never landed, the stale-pending sweep expires the
        // row and the Warning ReconcileStuckRefundsHandler logs is what a human acts on.
        return entry is null ? new RefundResult(RefundOutcome.Unknown) : MonobankCancelStatus.Read(entry.Status);
    }
}
