// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The platform-billing payment provider. Persisted by ORDINAL — append-only (a new provider goes at the
// END; never reorder, or stored rows silently relabel).
public enum BillingProvider
{
    LiqPay = 0,

    // #5162 — appended, not inserted: the column is `integer` (verified against the live
    // `platform.billing_payment_methods.provider`), so a value placed anywhere but the end would
    // relabel every stored row silently.
    Monobank = 1,
}
