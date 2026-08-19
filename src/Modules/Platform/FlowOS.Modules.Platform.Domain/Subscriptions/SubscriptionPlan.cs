// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The paid plan a subscription grants. Persisted by ORDINAL — append-only (a new tier goes at the END;
// reordering would silently relabel stored rows). One tier today (#3175); the free/core product is the
// ABSENCE of a subscription, not a Plan value — so there is no Free member here.
public enum SubscriptionPlan
{
    Pro = 0,
}
