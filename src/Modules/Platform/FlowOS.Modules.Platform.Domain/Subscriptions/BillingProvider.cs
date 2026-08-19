// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The platform-billing payment provider. Persisted by ORDINAL — append-only (a new provider goes at the
// END; never reorder, or stored rows silently relabel).
public enum BillingProvider
{
    LiqPay = 0,
}
