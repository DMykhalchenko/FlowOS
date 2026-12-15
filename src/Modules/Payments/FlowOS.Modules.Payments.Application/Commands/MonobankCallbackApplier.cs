// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5887 — the ONE place "verify → apply status" is written, shared by the live
// ProcessMonobankCallbackHandler and ReconcileMonobankInvoicesHandler's replay sweep, so the two
// paths cannot independently drift the way #5060/#5886 already warn about for other duplicated
// status logic in this same file family. Neither caller re-verifies the signature here — that
// happens once, at its own call site, against whichever credential and raw body that caller has.
public static class MonobankCallbackApplier
{
    // #5053 — see ProcessMonobankCallbackHandler's own note: the status vocabulary lives in
    // MonobankInvoiceStatus so the live callback and the reconcile/replay sweeps all read the same
    // whitelist. A saveCardData invoice's tokenization ping can carry no payment status of its own —
    // only run the transition when one is actually present.
    public static MonobankStatusOutcome? ApplyPaymentStatus(
        Payment payment, string status, string? failureCode, string rawBody, bool hasPaymentStatus,
        DateTimeOffset now, ILogger logger, string invoiceId)
    {
        if (!hasPaymentStatus)
            return null;

        var previous = payment.Status;
        var failedAt = payment.FailedAt;
        var outcome = MonobankInvoiceStatus.Apply(payment, status, failureCode, rawBody, now);

        if (outcome is MonobankStatusOutcome.Completed or MonobankStatusOutcome.SettledAfterFailure)
            ProviderReportedAmount.Flag(payment, MonobankCallbackPayload.ReadAmountKopecks(rawBody), now, logger, invoiceId);

        // #10901/#10905 — every transition says which payment moved, from what to what, and why; the Failed / Expired / AlreadySettled /
        // Completed outcomes used to log nothing, so how a payment became Failed could not be read back from the logs (prod 19.11,
        // flowos-ops#2855). An outcome that changed nothing (a replay, a duplicate) says so: «Failed» alone reads as a new failure.
        if (outcome is MonobankStatusOutcome.Failed or MonobankStatusOutcome.Expired or MonobankStatusOutcome.AlreadySettled or MonobankStatusOutcome.Completed)
            logger.LogInformation(
                "Monobank invoice {InvoiceId} reported {Status} (errCode {ErrCode}) for payment {PaymentId} (order {OrderId}, tenant {TenantId}): outcome {Outcome}, {PreviousStatus} -> {PaymentStatus}{Changed}, stored failure code {FailureCode}.",
                invoiceId, status, failureCode, payment.Id, payment.OrderId, payment.TenantId.Value, outcome, previous, payment.Status,
                previous == payment.Status ? " (no change)" : string.Empty, payment.FailureCode);

        if (outcome is MonobankStatusOutcome.Completed && previous is PaymentStatus.Failed)
            logger.LogWarning(
                "Monobank invoice {InvoiceId} completed {SinceFailure} after payment {PaymentId} was marked Failed with {FailureCode}; the failure grace window had not elapsed, so the payment is Completed.",
                invoiceId, failedAt is null ? null : now - failedAt, payment.Id, payment.FailureCode);

        // A `success` here is recorded by the caller (PaidTwice); a `reversed` returns that second sum and leaves the hand receipt alone.
        if (outcome is MonobankStatusOutcome.AcceptedByHand && status is not "success")
            AcceptedByHandWarning.Log(logger, payment, status, invoiceId);
        else if (outcome is MonobankStatusOutcome.NonTerminal)
            logger.LogInformation(
                "Monobank callback for invoice {InvoiceId} reported non-terminal status {Status}; payment left pending.",
                invoiceId, status);
        else if (outcome is MonobankStatusOutcome.SettledAfterFailure)
            logger.LogWarning(
                "Monobank invoice {InvoiceId} completed AFTER payment {PaymentId} was already marked Failed; moved straight to RefundOwed — the earlier failure is superseded, not reversed. Failed at {FailedAt} with {SupersededFailureCode}.",
                invoiceId, payment.Id, payment.FailedAt, payment.FailureCode);
        else if (outcome is MonobankStatusOutcome.ReversedAfterSettlement)
            logger.LogWarning(
                "Monobank invoice {InvoiceId} was reversed after payment {PaymentId} settled; recorded as Refunded.",
                invoiceId, payment.Id);
        else if (outcome is MonobankStatusOutcome.ReversedInPart)
            logger.LogWarning(
                "Monobank invoice {InvoiceId} reported reversed after payment {PaymentId} settled, but only a part of the charge went back; the charge is left as it is, not recorded as Refunded.",
                invoiceId, payment.Id);
        else if (outcome is MonobankStatusOutcome.Unrecognised)
            logger.LogWarning(
                "Monobank callback for invoice {InvoiceId} carried an unrecognised payment status {Status}; payment left unchanged.",
                invoiceId, status);

        return outcome;
    }

    // maskedPan format "444403******1902" — brand from the BIN (shared CardBrand.FromBin), last4
    // from the trailing digits. Expiry is never available from this webhook (see MaskedCardDisplay)
    // — never guessed.
    public static MaskedCardDisplay ParseMaskedPan(string? maskedPan)
    {
        if (string.IsNullOrWhiteSpace(maskedPan) || maskedPan.Length < 4)
            return new MaskedCardDisplay(CardBrand.Unknown, string.Empty, null, null);

        return new MaskedCardDisplay(CardBrand.FromBin(maskedPan[0]), maskedPan[^4..], null, null);
    }

    public static bool IsWalletCreation(string? walletStatus, string? walletCardToken) =>
        walletStatus == "created" && !string.IsNullOrWhiteSpace(walletCardToken);

    // #5888 — the LiqPay rule (a card is stored only after a payment that did not fail): a callback can
    // carry walletData.status=created next to a `failure`, and storing it leaves the payer a saved card
    // that never completed a charge. A tokenization ping with NO payment status and an in-flight status
    // still store — the token is real and a later terminal callback cannot walk a stored card back.
    public static bool ShouldStoreCard(string? walletStatus, string? walletCardToken, string? paymentStatus) =>
        IsWalletCreation(walletStatus, walletCardToken) && paymentStatus is not ("failure" or "reversed" or "expired");
}
