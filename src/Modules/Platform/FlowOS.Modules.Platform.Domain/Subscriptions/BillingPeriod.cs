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

public static class BillingPeriodPolicy
{
    // How far a purchase or a successful renewal at this period advances CurrentPeriodEndsAt — the period
    // selected at purchase IS the recurring cadence (owner ruling, #4531): a six-month purchase renews every
    // six months at the six-month price, never monthly at the month price.
    public static int Months(this BillingPeriod period) => period switch
    {
        BillingPeriod.Month => 1,
        BillingPeriod.SixMonth => 6,
        BillingPeriod.Year => 12,
        _ => throw new InvalidOperationException($"platform.subscription.unmapped_period_months:{period}"),
    };
}
