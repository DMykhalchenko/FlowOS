// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Security;

// DEC-069-A (#3419) ruling #6 — a provider refund call has three possible outcomes, not two. A timeout or
// an unparseable response is Unknown, never ConfirmedRejected: guessing "rejected" on an ambiguous result
// risks retrying a refund that already landed, which is the exact double-refund this feature exists to
// prevent. Unknown is resolved later by querying the provider's status endpoint, never by blind retry.
public enum RefundOutcome
{
    ConfirmedSuccess,
    ConfirmedRejected,
    Unknown,
}

public sealed record RefundResult(RefundOutcome Outcome, string? FailureCode = null);

// DEC-069-A (#3419) ruling #3 — v1 shipped one implementation of this seam, LiqPayRefundProvider. It is a
// seam per RAIL, not a single service: which one a refund goes to is decided by the provider that took
// the money (DEC-094 rule 1), read off the charge row's own Payment.Provider and resolved through
// IRefundProviderRegistry. #5054 — until then the only registered implementation was resolved
// unconditionally, so a monobank charge was refunded through LiqPay carrying a monobank invoice
// reference: it cannot land, and the reconciliation worker then re-queries LiqPay about it forever.
public interface IRefundProvider
{
    // The rail this implementation refunds. The registry keys on it, and two implementations claiming the
    // same one is a configuration error that refuses rather than picking arbitrarily (on first resolution,
    // which ProductionServiceGraphTests turns into a build failure).
    PaymentProvider Provider { get; }

    Task<RefundResult> RefundAsync(RefundReference reference, long amountKopecks, CancellationToken cancellationToken);

    // Ruling #6's query-before-retry policy, and its ONE caller is ReconcileStuckRefundsHandler, for every
    // row still Pending after the grace window. This comment used to name SettleRefundHandler as a second
    // caller "when a duplicate attempt would otherwise be blocked" — it never was one: that handler throws
    // payment.refund_already_pending and returns without asking the provider anything.
    Task<RefundResult> CheckStatusAsync(RefundReference reference, CancellationToken cancellationToken);
}

/// <summary>Everything a rail needs to name the charge it is reversing and the attempt doing it.</summary>
/// <remarks>
/// #5057 — a record rather than more parameters, because the two rails identify the SAME refund by
/// different fields and the port was shaped for only one of them. LiqPay matches a refund to the charge
/// by our own order reference; monobank's /invoice/cancel takes its own invoice id and knows nothing
/// about ours. Passing <c>ChargeOrderRef</c> to monobank produced a call that cannot land, and the sweep
/// then re-queried forever (#5054's defect, one rail further in).
///
/// <c>AttemptRef</c> is the second half. Monobank returns every cancellation against an invoice in one
/// <c>cancelList</c>, each entry carrying the <c>extRef</c> the merchant sent — so a status query can only
/// tell two refunds of one invoice apart by that reference. The port used to be handed the ORIGINAL
/// charge's reference for a status check, which names the invoice, not the attempt: with two refunds
/// outstanding it would answer about whichever one monobank listed first.
/// </remarks>
/// <param name="Payee">
/// #4544 — the PAYEE, not the tenant: a refund must go back through the very connection that took the
/// money (DEC-094 rule 1), and under hoteling that is the event's owner rather than the venue. Read it
/// off the order the settlement belongs to; refunding through a different party's credential is refused
/// by the provider, and would be a second party's money if it were not.
/// </param>
/// <param name="ChargeOrderRef">OUR reference for the charge being reversed — <c>Payment.ProviderOrderRef</c>.</param>
/// <param name="ChargeProviderReference">
/// The PROVIDER's own handle on that charge — monobank's invoice id. Null for a rail that has none, and
/// null when the charge row itself could not be loaded; a rail that needs it must say so rather than
/// substitute <paramref name="ChargeOrderRef"/>, which is a reference the provider has never seen.
/// </param>
/// <param name="AttemptRef">
/// This attempt's own unique reference (<c>{charge}:refund:{guid}</c>), already unique per attempt —
/// sent as monobank's <c>extRef</c> and matched back out of <c>cancelList</c>.
/// </param>
/// <param name="IsSoleRefundOfEntireCharge">
/// #5070 — ledger knowledge a rail cannot derive, and only a rail whose status endpoint answers about the
/// CHARGE needs it. LiqPay publishes no per-refund record at all: <c>action=status</c> takes the charge's
/// <c>order_id</c> and its whole response names one transaction, so the only refund-shaped answer it can
/// give is the charge-level <c>reversed</c> ("Payment refunded", read off LiqPay's own status doc,
/// 2026-09-04). Whether that reversal is THIS attempt is a question about our ledger, not about LiqPay:
/// it is, and only is, when nothing else could account for it — no other refund has settled against the
/// charge and this attempt covers its full amount. True says so; false leaves the answer
/// <see cref="RefundOutcome.Unknown"/> rather than attributing one refund's outcome to another (ruling #6).
/// Monobank ignores it — it correlates by <paramref name="AttemptRef"/> and needs no such inference.
/// </param>
public sealed record RefundReference(
    ConnectionOwner Payee,
    string ChargeOrderRef,
    string? ChargeProviderReference,
    string AttemptRef,
    bool IsSoleRefundOfEntireCharge);
