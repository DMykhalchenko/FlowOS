// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-248 item 3 (D20-R3) — what a rule grants. Persisted as a string, so the order carries no meaning.
//
// Points keeps what the learning-plan consumers already award (#6571) inside the same model: the defaults are rules of this
// kind. FreeClass and Discount are a grant here and a membership (Memberships, #7400) or a coupon (Payments, #8074) there, made
// from the event the grant raises.
public enum RewardKind
{
    Points,
    FreeClass,
    Discount,
    Badge,
}
