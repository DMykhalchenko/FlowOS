// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

/// <summary>What a monobank invoice status word meant for the payment it names.</summary>
public enum MonobankStatusOutcome
{
    /// <summary>Terminal success — the payment was settled.</summary>
    Completed,

    /// <summary>Terminal refusal (failure / reversed) — the payment was failed.</summary>
    Failed,

    /// <summary>
    /// The invoice's window closed with nobody paying — the payment was EXPIRED, not failed. Distinct
    /// from <see cref="Failed"/> on purpose: no card was refused, so reporting it as a decline would be
    /// factually wrong (owner ruling on #5053).
    /// </summary>
    Expired,

    /// <summary>A known in-flight state (created / processing / hold) — the payment was left pending.</summary>
    NonTerminal,

    /// <summary>A word this vocabulary does not know — the payment was left unchanged.</summary>
    Unrecognised,

    /// <summary>
    /// The provider says the invoice expired, but an authoritative path had already settled the payment
    /// — so nothing was done. An expiry must never overwrite a settlement (INV-PAY-016).
    /// </summary>
    AlreadySettled,

    /// <summary>
    /// A `success` callback arrived for a payment already marked <c>Failed</c> by an earlier (stale)
    /// callback — monobank's webhook delivery is unordered — AFTER its failure grace window lapsed. The
    /// consequences of the Failed callback (seat release, membership-purchase cancellation) are not
    /// reversed; the payment moves straight to <c>RefundOwed</c> instead (#5060). Inside the grace window
    /// nothing was undone and the outcome is <see cref="Completed"/> (#10908).
    /// </summary>
    SettledAfterFailure,

    /// <summary>
    /// `reversed` arrived for a payment already settled — the money went back in the provider's own
    /// dashboard, and the payment was recorded as Refunded (#5890).
    /// </summary>
    ReversedAfterSettlement,

    /// <summary>
    /// `success` or `reversed` for a checkout the host has since accepted by hand — the row records the hand-taken money and was left as it is (#12365).
    /// </summary>
    AcceptedByHand,

    /// <summary>
    /// `reversed` for a settled payment whose cancelList shows only a part of the charge went back — the charge is left as it is, never marked Refunded for a sum that did not leave (#12367).
    /// </summary>
    ReversedInPart,
}

// #5053 — the invoice-status vocabulary, in ONE place, because two paths now read it.
//
// It used to live inline in ProcessMonobankCallbackHandler, when the webhook was the only reader. It is
// not any more: the Acquiring doc says the callback fires on every status change "окрім статусу expired",
// so `expired` is the one word a webhook can NEVER deliver, and the only way to learn it is the status
// re-query (ReconcileMonobankInvoicesHandler). Two copies of a whitelist whose whole purpose is to refuse
// to guess would drift silently — and the two failure modes it exists to prevent (#3830 settling an
// in-flight ping as Failed, #5052 settling `processing` as Completed) are both invisible in the row,
// which is exactly the drift nobody would notice.
public static class MonobankInvoiceStatus
{
    // #12367 — the sum of the SUCCESSFUL cancellations of the invoice body: monobank reports a refund as a cancelList entry with its amount (finalAmount is only «after refunds», and is not read).
    // Null when the body carries no readable successful entry, so an unknown never reads as «a part».
    public static long? ReturnedKopecks(string evidence)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(evidence);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object
                || !document.RootElement.TryGetProperty("cancelList", out var list) || list.ValueKind != System.Text.Json.JsonValueKind.Array)
                return null;

            long sum = 0;
            foreach (var entry in list.EnumerateArray())
                if (entry.ValueKind == System.Text.Json.JsonValueKind.Object
                    && entry.TryGetProperty("status", out var status) && status.ValueKind == System.Text.Json.JsonValueKind.String && status.GetString() is "success"
                    && entry.TryGetProperty("amount", out var amount) && amount.ValueKind == System.Text.Json.JsonValueKind.Number && amount.TryGetInt64(out var kopecks) && kopecks > 0)
                    sum += kopecks;

            return sum > 0 ? sum : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Applies <paramref name="status"/> to <paramref name="payment"/> and says what it meant. Transitions
    /// only on a TERMINAL word; the caller logs, because a lost webhook and a re-query are worth different
    /// sentences even though the vocabulary is the same.
    /// </summary>
    public static MonobankStatusOutcome Apply(
        Payment payment, string status, string? failureCode, string evidence, DateTimeOffset now)
    {
        // #3830 — a WHITELIST, not an else. Monobank's invoice webhook fires on every status change, and
        // an intermediate one (a hold placed, an invoice created) is not a refusal; the previous catch-all
        // marked such a payment Failed while its invoice was still live. That was already wrong and merely
        // invisible: nothing consumed MonobankPaymentFailed, so the row simply carried a wrong status. It
        // stops being invisible the moment a subscriber acts on the event — the membership purchase is
        // cancelled and its order voided, and the genuine "success" that follows is then swallowed by
        // MarkCompletedByMonobank's IsSettleable guard, leaving the client charged with nothing to show
        // and no automatic refund anywhere.
        //
        // #5052 — `processing` is NOT a settlement. It sits in monobank's vocabulary alongside created and
        // hold as an in-flight state, and settling on it hands the client a seat and a membership before
        // the money is confirmed. Should the invoice then resolve to failure, nothing can walk that back:
        // the row is Completed, so IsSettleable is false and the failure branch returns without touching
        // it — the mirror image of the #3830 trap above.
        //
        // So only a terminal outcome moves the payment, the three known non-terminal states are named
        // explicitly rather than left to the unrecognised branch, and an unknown word leaves the payment
        // UNCHANGED. Guessing "failed" from a word nobody recognises is the one answer that cannot be
        // walked back.
        // #12365 — a word about the invoice of a checkout the host has since accepted by hand: `success` is a SECOND sum for the same order, and `reversed` returns that
        // second sum, never the receipt this row records.
        if (status is "success" or "reversed" && payment.IsAcceptedByHandOverOnlineCheckout)
            return MonobankStatusOutcome.AcceptedByHand;

        switch (status)
        {
            case "success":
                // #5060 — webhook delivery is unordered: a stale `failure` can arrive before this fresher
                // `success` for the same invoice. IsSettleable is already false on a Failed row, so
                // MarkCompletedByMonobank would silently no-op and swallow a genuine settlement — checked
                // BEFORE calling it, not folded into that method, because a Failed row already has
                // consequences (seat release, membership cancellation) that a plain Completed flip would
                // contradict rather than compensate.
                if (payment.Status is PaymentStatus.Failed)
                {
                    // #10908 — inside the failure grace window it is an ordinary success (Completed); only after the lapse is it RefundOwed.
                    var inGrace = payment.MarkCompletedByMonobankAfterFailure(evidence, now);
                    payment.RecordCardLastDigits(CardLastDigits.FromMonobankBody(evidence));
                    return inGrace
                        ? MonobankStatusOutcome.Completed
                        : MonobankStatusOutcome.SettledAfterFailure;
                }

                payment.MarkCompletedByMonobank(evidence, now);
                payment.RecordCardLastDigits(CardLastDigits.FromMonobankBody(evidence));
                return MonobankStatusOutcome.Completed;

            // EXPIRED IS NOT A REFUSAL, and it does not share the branch below (owner ruling on #5053).
            // Nobody's card was declined — the invoice's hour ran out with nobody paying, which is
            // precisely what INV-PAY-016 already models as `Expired`, except that here it is the
            // provider's own answer rather than a local presumption. Grouping it with `failure` was
            // harmless only while the branch was UNREACHABLE; making it reachable would have started
            // counting every abandoned monobank checkout as a payment decline in the funnel
            // (PaymentsFunnelDimensionExtractor maps MonobankPaymentFailed → "Failed") and shown the host
            // a FailureCode for a card that was never presented. The seat and the membership are released
            // either way — both events have consumers — so what this branch decides is what the studio is
            // TOLD, and telling them "declined" would send them looking for a payment problem that does
            // not exist.
            case "expired":
                // ASKED BEFORE CALLED, because Expire() is not idempotent the way the two Mark* methods
                // are: it throws `payment.invalid_transition` on a row that is neither Pending nor
                // already Expired, where they return silently. That asymmetry is INV-PAY-016's and is
                // correct — a settlement is authoritative, an expiry is only a presumption, so an expiry
                // must never overwrite one. The row this protects is real: the sweep reads its batch up
                // front, and a webhook or a host action can settle a row before this line runs.
                if (payment.Status is not (PaymentStatus.Pending or PaymentStatus.Expired))
                    return MonobankStatusOutcome.AlreadySettled;

                payment.Expire(now);
                return MonobankStatusOutcome.Expired;

            // #5890 — `reversed` after the payment settled is money going BACK, not a refusal:
            // MarkFailedByMonobank no-ops on a non-settleable row, so it used to vanish.
            case "reversed" when payment.Status is PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed:
                // #12367 — what the invoice's cancelList says went back; unreadable or empty is "not reported", and then the word stands as it always did.
                var returned = ReturnedKopecks(evidence);
                if (payment.IsPartialProviderReturn(returned))
                    return MonobankStatusOutcome.ReversedInPart;

                payment.MarkReversedByProvider(evidence, now, returned);
                return MonobankStatusOutcome.ReversedAfterSettlement;

            case "failure" or "reversed":
                // WHITESPACE, not just null. `MarkFailedByMonobank` opens with
                // ArgumentException.ThrowIfNullOrWhiteSpace, and both readers of `errCode` produce ""
                // rather than null for `"errCode": ""` (PaymentEndpoints' GetString, and the status
                // client's own record). A `??` guard therefore lets "" straight through into a throw —
                // on the webhook a 500 monobank retries against a condition no retry can fix (ADR-0009's
                // IP-ban caveat), and on the sweep an aborted batch.
                payment.MarkFailedByMonobank(
                    string.IsNullOrWhiteSpace(failureCode) ? "monobank.provider_failed" : failureCode,
                    evidence, now);
                return MonobankStatusOutcome.Failed;

            case "created" or "processing" or "hold":
                return MonobankStatusOutcome.NonTerminal;

            default:
                return MonobankStatusOutcome.Unrecognised;
        }
    }
}
