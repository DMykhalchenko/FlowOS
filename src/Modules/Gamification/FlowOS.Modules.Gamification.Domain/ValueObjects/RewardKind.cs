// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-248 item 3 (D20-R3) — what a rule grants. Persisted as a string, so the order carries no meaning.
//
// Points keeps what the learning-plan consumers already award (#6571) inside the same model: the defaults are rules of this
// kind. FreeClass and Discount are stored as rules only — their fulfilment (a one-visit membership, a coupon) belongs to
// Memberships and Payments and is a separate Task each; until then a rule of that kind awards nothing (RewardRule.IsFulfilled).
public enum RewardKind
{
    Points,
    FreeClass,
    Discount,
    Badge,
}
