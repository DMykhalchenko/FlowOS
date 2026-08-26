// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The billing cadence a Pro subscription is purchased and renews on (DEC-093, supersedes DEC-088 — #4531).
// There is ONE paid tier; 500 / 2 700 / 5 000 UAH are this enum's three periods, not three plans. Persisted
// by ORDINAL and append-only, same rule as SubscriptionStatus/SubscriptionPlan — a new period goes at the
// end, values are never renumbered.
public enum BillingPeriod
{
    Month = 0,
    SixMonth = 1,
    Year = 2,
}
