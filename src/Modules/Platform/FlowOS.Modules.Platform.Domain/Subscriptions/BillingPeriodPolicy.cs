// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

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
