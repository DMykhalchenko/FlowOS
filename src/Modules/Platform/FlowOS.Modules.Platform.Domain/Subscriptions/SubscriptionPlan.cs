// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The paid plan a subscription grants. Persisted by ORDINAL — append-only (a new tier goes at the END;
// reordering would silently relabel stored rows; a rename is safe since only the number persists).
// The free/core product is the ABSENCE of a subscription, not a Plan value — so there is no Free member.
//
// DEC-093 (2026-08-26, owner correction of DEC-088): FlowOS sells exactly ONE paid subscription. The
// 500 / 2700 / 5000 UAH figures are its three BILLING PERIODS (month / six months / year), not three
// tiers — see BillingPeriod. Starter and Business are the remains of DEC-088's three-tier reading and
// were never sold; they are left here UNSOLD rather than deleted, because this enum is persisted by
// ordinal and renumbering it for tidiness is exactly the silent-relabel hazard above.
//
// Do not build a capability check on this enum. Every entitlement gate is plan-agnostic by design:
// IProEntitlementQuery.IsProAsync -> Subscription.GrantsPro reads Status and never Plan, so no value
// here grants more than another. The tier-rank ladder built for DEC-088 (SubscriptionTierRank,
// Subscription.GrantsAtLeast, IProEntitlementQuery.IsAtLeastAsync, #4476) is wired end to end but has
// no consumer at the top — a documented dead mechanism, not an active ladder.
public enum SubscriptionPlan
{
    Pro = 0,       // The one paid subscription. Priced by BillingPeriod, not by this value.
    Starter = 1,   // Unsold — DEC-088 residue, retained only because the ordinal is persisted.
    Business = 2,  // Unsold — DEC-088 residue, retained only because the ordinal is persisted.
}
