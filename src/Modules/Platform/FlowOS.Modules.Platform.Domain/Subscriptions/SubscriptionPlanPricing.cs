// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The DEC-088 monthly price per plan (docs/domain/decision-log.md), read here rather than duplicated at
// each caller — the same table SubscriptionPlan.cs's own doc comment states. The initial-purchase capture
// (#4477) is the first caller; SubscriptionChargeOptions.MonthlyPrice stays the flat legacy Pro renewal
// price the scheduler already uses and is untouched by this table.
public static class SubscriptionPlanPricing
{
    public static Money MonthlyPriceFor(SubscriptionPlan plan) => plan switch
    {
        SubscriptionPlan.Starter => Money.FromUah(500),
        SubscriptionPlan.Pro => Money.FromUah(2500),
        SubscriptionPlan.Business => Money.FromUah(5000),
        _ => throw new InvalidOperationException($"platform.subscription.unmapped_plan_price:{plan}"),
    };
}
