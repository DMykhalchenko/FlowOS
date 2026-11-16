// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// DEC-260 D23-O2 / D23-K8 — «Куди повертаємо»: the way a refund goes, a tenant setting.
//
// Persisted by ORDINAL, so append-only and every value carries its number: a new way goes at the END.
public enum RefundDestination
{
    // The default — back through the connection that took the money (DEC-094 rule 1).
    SameWay = 0,

    // The studio hands the money back in cash and records it; no provider call.
    Cash = 1,
}
