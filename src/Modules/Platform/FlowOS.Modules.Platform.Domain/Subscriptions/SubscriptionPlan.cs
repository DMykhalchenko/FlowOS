// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The paid plan a subscription grants. Persisted by ORDINAL — append-only (a new tier goes at the END;
// reordering would silently relabel stored rows; a rename is safe since only the number persists).
// The free/core product is the ABSENCE of a subscription, not a Plan value — so there is no Free member
// here. Three tiers per DEC-088 (docs/domain/decision-log.md): Pro=0 is the original single tier
// (#3175, Shop + Gamification) and is kept as the 2500 UAH/month "Growth" tier's enum name to avoid
// renaming it across every `IsProAsync`/`GrantsPro` call site — those remain a valid "on ANY paid tier"
// check since the tiers are cumulative (each higher tier is a strict superset of the one below).
// Starter/Business are new (#4333); their ordinal position reflects introduction order, not price order
// — DEC-088 is the source of truth for tier price and capability ranking, not this enum's numbering.
public enum SubscriptionPlan
{
    Pro = 0,       // "Growth" tier, 2500 UAH/month — Shop, Gamification, revenue-protection automations.
    Starter = 1,   // 500 UAH/month — the entry paid tier: online payment-provider connect only.
    Business = 2,  // 5000 UAH/month — Advanced Analytics, AI Assistant, full Integrations.
}
