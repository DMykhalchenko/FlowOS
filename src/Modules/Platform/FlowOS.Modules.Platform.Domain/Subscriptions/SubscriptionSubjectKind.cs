// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// WHO holds a Pro subscription. Persisted by ORDINAL — append-only: a new kind goes at the END, and
// existing values are never reordered (an insert would silently relabel stored rows). Two subjects today
// (#3175): a studio (keyed by its TenantId) and a solo practitioner (keyed by their PlatformActorId).
public enum SubscriptionSubjectKind
{
    Studio = 0,
    Practitioner = 1,
}
