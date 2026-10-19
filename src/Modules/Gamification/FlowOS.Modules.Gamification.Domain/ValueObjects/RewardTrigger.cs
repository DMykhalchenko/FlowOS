// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-248 items 1–2 (D20-R2) — the facts a rule can react to. Persisted as a string (the RewardOwnerKind precedent), so the order
// carries no meaning and a value may be added anywhere.
//
// A CLOSED set on purpose, and the reason is D20-R7 / RES-007: a trust signal is never a trigger. There is no member for one, the
// factory of RewardRule refuses any value that is not defined here, and Gamification references no Attendance or Trust type — so a
// rule cannot name a signal, and the architecture guard (GamificationNeverRewardsTrustGuardTests) fails the build if a member or a
// consumer for one appears.
public enum RewardTrigger
{
    // Internal to the learning-plan consumers (#6571): the default rules react to them, an owner cannot create a rule on them.
    Enrolled,
    StepCompleted,

    // The three triggers of the MVP (D20-R2). PlanCompleted has an evaluator (the learning-plan consumers); Attendances and
    // StreakWeeks are defined so a rule can be stored once their consumers exist, but are refused at creation until then
    // (RewardRule.IsAvailable).
    PlanCompleted,
    Attendances,
    StreakWeeks,
}
