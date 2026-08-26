// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// SubscriptionPlan's persisted ordinal (Pro=0, Starter=1, Business=2) is INTRODUCTION order, append-only
// per that enum's own doc comment — it is never safe to compare with `<`/`>=`. DEC-088 (decision-log.md)
// orders the tiers by price/capability instead: Старт(500) < Розвиток/Pro(2500) < Бізнес(5000). This is the
// one place that price-rank ordering lives; every "at least tier X" check goes through it, never through
// the enum's own int value.
public static class SubscriptionTierRank
{
    private static readonly IReadOnlyDictionary<SubscriptionPlan, int> Ranks = new Dictionary<SubscriptionPlan, int>
    {
        [SubscriptionPlan.Starter] = 1,
        [SubscriptionPlan.Pro] = 2,
        [SubscriptionPlan.Business] = 3,
    };

    public static int Of(SubscriptionPlan plan) => Ranks[plan];

    public static bool IsAtLeast(SubscriptionPlan actual, SubscriptionPlan minimum) => Of(actual) >= Of(minimum);
}
