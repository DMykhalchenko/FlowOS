// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// #4537 — Platform-only vocabulary for a percentage reduction off a subscription's list price. A 100%
// discount is a comp: the subject is entitled without ever being charged. Deliberately NOT the
// Booking/Payments `Discount` concept (client-facing studio→client pricing, a different bounded context and
// a different money flow) — reusing that vocabulary here would collapse "why is FlowOS not charging this
// studio its Pro fee" into "why is this studio not charging its client full price", which are unrelated
// facts that happen to share an English word (AGENTS.md: platform billing stays separate from studio client
// payments).
public readonly record struct SubscriptionDiscount(int PercentOff, string Reason, int? RemainingPeriods)
{
    public bool IsFullComp => PercentOff == 100;

    public static SubscriptionDiscount Create(int percentOff, string reason, int? validForPeriods)
    {
        if (percentOff is < 1 or > 100)
            throw new InvalidOperationException("platform.subscription.discount_percent_invalid");
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("platform.subscription.discount_reason_required");
        if (validForPeriods is <= 0)
            throw new InvalidOperationException("platform.subscription.discount_periods_invalid");

        return new SubscriptionDiscount(percentOff, reason.Trim(), validForPeriods);
    }

    // Applied to the LIST price (SubscriptionPlanPricing) — the discounted amount, never the list price, is
    // what the subject is contractually bound by (mirrors DEC-093/#4402's page-vs-charge rule).
    public Money Apply(Money listPrice) =>
        Money.FromKopecks((long)Math.Round(listPrice.Kopecks * (100 - PercentOff) / 100m, MidpointRounding.AwayFromZero));
}
