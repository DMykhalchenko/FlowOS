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

    // #4544 — the PAYEE, not the tenant: a refund must go back through the very connection that took the
    // money (DEC-094 rule 1), and under hoteling that is the event's owner rather than the venue. Read it
    // off the order the settlement belongs to; refunding through a different party's credential is
    // refused by the provider, and would be a second party's money if it were not.
    Task<RefundResult> RefundAsync(ConnectionOwner payee, string providerOrderRef, long amountKopecks, CancellationToken cancellationToken);

    // Ruling #6's query-before-retry policy: called by SettleRefundHandler when a duplicate attempt would
    // otherwise be blocked, and by the reconciliation worker for every row still Unknown.
    Task<RefundResult> CheckStatusAsync(ConnectionOwner payee, string providerOrderRef, CancellationToken cancellationToken);
}
