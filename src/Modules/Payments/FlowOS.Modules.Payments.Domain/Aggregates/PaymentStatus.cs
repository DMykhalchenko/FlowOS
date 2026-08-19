// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

public enum PaymentStatus
{
    Pending = 1,
    Completed = 2,
    Failed = 3,
    Refunded = 4,
    // Host recorded offline receipt (cash / POS / manual online).
    Accepted = 5,
    // DEC-069 — the booking this payment funded was cancelled: money is owed back, but no provider
    // refund call has been made (that is #3419's scope). A human settles it manually today.
    RefundOwed = 6,
    // #3417 — no callback ever arrived and the in-flight window has run out. This is a PRESUMPTION about
    // an abandoned checkout, not a statement that the money did not move: a late callback still settles
    // the row (see Payment.IsSettleable). Its point is that Pending stops being an absorbing state, so
    // one stranded row no longer blocks credential rotation tenant-wide (INV-PAY-012 / INV-PAY-016).
    Expired = 7,
    // DEC-069-A (#3419) — a `SettlementKind.Refund` attempt row whose provider call came back explicitly
    // rejected. Only the refund-attempt row transitions here; the original charge row it targeted stays
    // `RefundOwed` so a host can retry. An AMBIGUOUS outcome (timeout, no definitive response) is never
    // mapped here — ruling #6 keeps that row `Pending` for the reconciliation worker to resolve, because
    // guessing "rejected" on an ambiguous result risks a refund that actually landed being retried.
    RefundFailed = 8,
}
