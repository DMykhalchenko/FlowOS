// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The subscription lifecycle state (billing-subscription-ux.md). Persisted by ORDINAL — append-only.
// Only Trialing and Active grant Pro; PastDue keeps access during the dunning grace but is a warning
// state; Suspended and Cancelled do not grant Pro (the subject lapses to the free/core product, data
// preserved).
public enum SubscriptionStatus
{
    Trialing = 0,
    Active = 1,
    PastDue = 2,
    Suspended = 3,
    Cancelled = 4,
}
