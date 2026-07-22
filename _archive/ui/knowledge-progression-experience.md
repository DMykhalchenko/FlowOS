# Knowledge Progression and Learning Paths Experience

Trace IDs: TRC-KNOWLEDGE-PROGRESSION-001
Related: #355

## Purpose

Define the learning-path and knowledge-progression experience: structured paths, content unlock rules, prerequisites, and progression gating. The LearningPath/Enrolment domain model is authoritative in `docs/architecture/domain/content-hub-blueprint.md`; content authoring/feed in `content-engagement-experience.md`; loyalty ranks in `loyalty-rewards-experience.md`. This document specifies the progression UX and unlock rules over them. Low priority (P3).

## Learning Paths

- A **learning path** is an ordered set of content/modules a member progresses through (LearningPath/Enrolment per `content-hub-blueprint.md`); the UI shows the path, the member's position, completed vs locked steps, and next action.
- Progress is per member and tenant-scoped; completion is recorded against enrolment.

## Content Unlock Rules

Content/steps unlock by one or more configurable conditions:

| Condition | Source |
|---|---|
| Prerequisite step completed | this path / learning model |
| Rank / loyalty tier reached | `loyalty-rewards-experience.md` |
| Achievement earned | gamification (#439) |
| Attendance threshold | attendance |
| Trainer approval | manual gate |

- Unlock evaluation is server-authoritative; locked steps are shown with the condition needed (locked-state pattern from `packaging-pricing-entitlement-ux.md`), never silently hidden.

## Trainer-Approved Progression

- Some steps require explicit instructor approval to advance (e.g. a skill sign-off); the member sees a "pending approval" state and the instructor has an approve action (role-gated), recorded auditably.

## Community Access Rules

- Reaching a path milestone/rank can unlock community access (member-only content/feed segments per `content-engagement-experience.md`); access is entitlement/visibility-checked server-side.

## AI-Assisted Recommendations

- Recommended next paths/content are advisory and follow `ai-capability-strategy.md` (opt-in, auditable, human-acted); they never auto-enrol or auto-unlock.

## Delivery & Notifications

- Unlocks and approvals notify the member via the notification pipeline (`notifications-ux.md`); unlocked content can be delivered/announced via Telegram (`telegram-experience.md`), respecting preferences and quiet hours.

## States & Accessibility

- Path/step states (locked, available, in-progress, pending-approval, completed) follow `frontend-architecture-and-client-experience.md`; progression indicators are not colour-only and are screen-reader described.

## Follow-Up Implementation Tasks

- Build the learning-path view (steps, progress, locked/next) over LearningPath/Enrolment.
- Implement the configurable unlock-rule evaluator (prerequisite/rank/achievement/attendance/trainer-approval), server-authoritative.
- Add trainer approval workflow and community-access unlocks.
- Wire unlock/approval notifications + Telegram delivery and optional AI next-step recommendations.

## References

- `docs/architecture/domain/content-hub-blueprint.md`
- `docs/ui/content-engagement-experience.md`
- `docs/ui/loyalty-rewards-experience.md`
- `docs/ui/packaging-pricing-entitlement-ux.md`
- `docs/architecture/ai-capability-strategy.md`
- `docs/ui/notifications-ux.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
