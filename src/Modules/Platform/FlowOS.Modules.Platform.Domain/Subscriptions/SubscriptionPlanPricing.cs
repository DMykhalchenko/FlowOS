// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// DEC-093 (supersedes DEC-088, docs/domain/decision-log.md): there is ONE paid tier (Pro), priced by
// BillingPeriod — not three plans. The same table drives both the initial purchase capture
// (StartSubscriptionPurchaseHandler) and every renewal charge (InitiateSubscriptionChargeHandler), so a
// six-month purchase renews at the six-month price, never falling back to a flat monthly amount (#4531).
public static class SubscriptionPlanPricing
{
    public static Money PriceFor(BillingPeriod period) => period switch
    {
        BillingPeriod.Month => Money.FromUah(500),
        BillingPeriod.SixMonth => Money.FromUah(2700),
        BillingPeriod.Year => Money.FromUah(5000),
        _ => throw new InvalidOperationException($"platform.subscription.unmapped_period_price:{period}"),
    };
}
