// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// DEAD MECHANISM, kept deliberately and named as such (#4476). Measured 2026-09-01: its only caller is
// Subscription.GrantsAtLeast, which is itself reached only through IProEntitlementQuery.IsAtLeastAsync,
// which no consumer calls — a live-looking chain with nothing at the top of it.
// Built for DEC-088's three-tier ladder (Старт 500 < Розвиток/Pro 2500 < Бізнес 5000). DEC-093 (owner
// correction 2026-08-26) established that FlowOS sells ONE paid subscription and those figures are its
// billing PERIODS, not tiers — so there is no price rank to order and nothing calls this.
//
// The premise it was built on is still true and is why it is not simply deleted: SubscriptionPlan's
// persisted ordinal (Pro=0, Starter=1, Business=2) is INTRODUCTION order, append-only, and is never
// safe to compare with `<`/`>=`. If a real ladder is ever sold, rank belongs here rather than in the
// enum's int value. Until then, the entitlement check is IProEntitlementQuery.IsProAsync, which is
// plan-agnostic by design.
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
