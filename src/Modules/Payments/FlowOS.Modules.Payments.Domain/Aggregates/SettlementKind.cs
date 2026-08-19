// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

// ADR-0017 — what a settlement row IS, independently of how far it has got (that is PaymentStatus).
// A charge and a comp both settle an order; only one of them moves money.
//
// Persisted by ORDINAL, so this is append-only and every value carries its number explicitly: a new kind
// goes at the END, since inserting one would silently relabel stored rows.
public enum SettlementKind
{
    // Money the provider is collecting — the online checkout (LiqPay/monobank) and the in-person POS
    // charge alike. The only kind that must not be zero.
    Charge = 0,

    // Money received away from a provider and recorded afterwards: cash at the desk, a manual transfer.
    Cash = 1,

    // The host waives the amount. Settles the order with no money and, unlike an absent row, SAYS SO —
    // which is what makes a host-added participant distinguishable from an abandoned checkout (#3416).
    Comp = 2,

    // Money returned to the payer. Contributes negatively: it undoes an earlier settlement.
    Refund = 3,

    // The remainder is given up on without money changing hands and without calling it a gift.
    WriteOff = 4,

    // An explicit, unpaid-out credit the studio owes the payer — a cheaper-class repoint's overpayment
    // (#3447). Money never left the studio for this row, so unlike Refund it must NOT subtract from the
    // balance: it documents an obligation the way Comp documents a waiver, it does not settle anything.
    CreditOwed = 5,
}
