// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

// DEC-069-A (#3419) ruling #5 — how a Refunded row got there, not what state it is in (that's
// PaymentStatus). Persisted by ORDINAL, so append-only: a new source goes at the end.
public enum RefundSource
{
    // A real IRefundProvider call confirmed the money moved.
    Provider = 0,
    // A host attested the refund happened via the provider's own back-office dashboard, out of band.
    // Recorded distinctly so a report can say "attested by a human", not silently imply provider-confirmed.
    ManualReconciliation = 1,
}
