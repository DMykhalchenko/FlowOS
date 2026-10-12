# Gamification Framework

Trace IDs: TRC-GAMIFICATION-001
Related: #330

> **D20 (DEC-247, DEC-248, owner 2026-10-12).** The leaderboard is **withdrawn** (a student sees only their own data; `GET /gamification/leaderboard` is removed). The owner configures reward rules «за що → що» in a reduced `RewardRule {Trigger, Threshold, RewardKind, Value, Owner}` with `RewardOwner = Studio | Practitioner`; triggers of the MVP are attendances, a completed plan and a streak of weeks, rewards are a free class (a one-visit membership), a discount (a coupon, later) and a badge. A trust signal is never a trigger (RES-007). The `Program` / `Rule` model below is built only in this reduced form.

## Purpose

Define a tenant-configurable gamification framework that FlowOS modules can reuse without hardcoding one reward model into booking, attendance, membership, shop, or notification workflows.

The framework supports wellness and studio engagement patterns while staying modular enough for other tenant preferences and industries.

## Core Rule

Gamification is event-driven.

Do not hardcode achievements, rewards, points, streaks, or leaderboards inside booking, attendance, payment, membership, or shop services. Source modules emit domain/application events. Gamification policies evaluate those events and create gamification outcomes through their own commands and state.

## Principles

- Tenant-owned gamification data is scoped by `TenantId`.
- Gamification is opt-in and configurable per tenant.
- Modules expose events and read models; they do not own gamification rules.
- Rewards must be understandable, reversible where practical, and auditable.
- Engagement should support motivation without dark patterns or spam.
- Sensitive or age-inappropriate competition can be disabled by tenant policy.
- Public rankings are optional and must respect privacy settings.

## Core Concepts

| Concept | Purpose |
|---|---|
| Program | Tenant-level gamification setup that enables points, badges, rewards, levels, challenges, or leaderboards. |
| Rule | Event-driven condition that grants progress, points, rewards, badges, or challenge completion. |
| Point Account | Tenant-scoped balance or ledger for a participant and point type. |
| Point Transaction | Immutable grant, spend, adjustment, expiry, or reversal record. |
| Reward | Redeemable benefit, discount, credit, perk, or recognition. |
| Achievement | One-time or repeatable recognition for meeting defined criteria. |
| Badge | Visual marker awarded by achievements, milestones, or manual tenant action. |
| Challenge | Time-bounded objective with participation rules, progress, and completion conditions. |
| Level | Progression tier based on experience, points, visits, or configured milestones. |
| Streak | Consecutive eligible activity count with break and grace rules. |
| Leaderboard | Optional ranked view for configured metrics and participant scope. |
| Celebration | UI/notification treatment for a completed achievement, reward, level, or challenge. |

## Tenant Configuration Model

| Area | Tenant-configurable options |
|---|---|
| Program status | Enable/disable gamification globally and per module. |
| Point names | Custom display names such as points, credits, stars, energy, or studio-specific labels. |
| Point types | Separate ledgers for loyalty points, internal credits, experience, or seasonal points. |
| Earning rules | Event source, condition, value, cap, cooldown, and expiry. |
| Spending rules | Redeemable rewards, minimum balance, expiry, and approval requirements. |
| Rewards | Names, descriptions, eligibility, redemption windows, limits, and fulfillment behavior. |
| Achievements | Criteria, recurrence, badge, visibility, and celebration style. |
| Challenges | Participant scope, dates, rules, progress source, rewards, and leaderboard visibility. |
| Levels | Thresholds, names, visual treatment, benefits, and reset/season behavior. |
| Badges | Tenant theme, icon, name, description, visibility, and rarity. |
| Leaderboards | Metric, participant scope, privacy mode, reset cadence, and opt-out policy. |
| Notifications | Channels, templates, quiet hours, frequency caps, and celebration intensity. |
| Participation | Role, age, membership, consent, and tenant policy eligibility. |

Configuration rules:
- Tenant defaults can be seeded by FlowOS but remain tenant-owned settings.
- Disabled modules cannot trigger new gamification outcomes.
- Rule changes apply prospectively unless an explicit recalculation job is designed and audited.
- Tenant-specific visual themes must stay within accessibility and product-language rules.
- Platform defaults must not expose cross-tenant data or shared ranking state.

## Rewards and Points Framework

### Point Transactions

Point balances are derived from a ledger of transactions.

| Transaction type | Example |
|---|---|
| Grant | Client attends a class and earns loyalty points. |
| Spend | Client redeems points for a tenant-defined reward. |
| Adjustment | Admin corrects an accidental grant. |
| Expiry | Seasonal points expire after tenant-defined date. |
| Reversal | Booking cancellation reverses previously granted points where policy requires. |

Point rules:
- Transactions include `TenantId`, participant, source event/reference, point type, amount, reason, and correlation id.
- Negative balances are disallowed unless tenant policy explicitly supports credit-like behavior.
- Reversal uses linked transaction references instead of deleting history.
- Points granted from uncertain payment or attendance states remain pending until the source state is settled.

### Rewards

Reward types:
- discount or coupon
- free or discounted class
- membership perk
- shop credit
- internal studio credit
- recognition-only reward
- manual fulfillment reward

Reward rules:
- Redemption validates tenant, participant eligibility, balance, expiry, and reward availability.
- Rewards that affect payments, refunds, or credits must call the relevant application contracts.
- Manual fulfillment rewards require admin visibility and audit.
- Reward names and descriptions are tenant-configurable but must not misrepresent financial value.

## Achievements, Badges, and Progression

Achievement examples:
- first class attended
- 5 visits
- 30-day streak
- referral reward
- birthday reward
- no-cancellation month
- first shop purchase
- challenge completed

Achievement rules:
- Criteria are evaluated from events or approved read models.
- Achievements can be one-time, recurring, seasonal, or challenge-scoped.
- Repeatable achievements define cooldown or reset behavior.
- Badge awards are outcomes of achievement or challenge rules, not separate hidden logic.

Progression options:
- levels based on experience points
- loyalty tiers based on completed visits or spend
- streaks based on attendance cadence
- seasonal progression reset
- challenge-specific progress bars

Progression rules:
- Level thresholds are tenant-configurable.
- Streaks define eligible activity, grace periods, timezone behavior, and reset rules.
- Progress bars must show current value, target, and next action where user-visible.
- Tenant admins can disable public display of participant progress.

## Challenge Framework

Challenge types:
- attendance challenge
- streak challenge
- referral challenge
- seasonal event
- membership engagement challenge
- shop or wellness bundle challenge
- team or class-group challenge

Challenge configuration:
- name and description
- start/end dates
- participant eligibility
- opt-in or automatic participation
- progress source
- completion criteria
- reward outcome
- leaderboard visibility
- notification rules

Challenge rules:
- Challenge progress is tenant-scoped and participant-scoped.
- Late event processing must be idempotent.
- Timezone is resolved from tenant settings unless a challenge explicitly states otherwise.
- Team challenges must not reveal private participant data without opt-in.
- Completed challenge rewards follow the same reward validation rules as normal rewards.

## Leaderboards and Rankings

Leaderboard modes:
- private personal rank
- tenant-wide public rank
- class/group rank
- team rank
- anonymized rank
- disabled

Leaderboard rules:
- Leaderboards are opt-in or tenant-controlled with privacy-safe defaults.
- Sensitive contexts, minors, medical/wellness progress, or low-participation groups should default to private or disabled.
- Tie-breaking rules are explicit and stable.
- Reset cadence is configured per leaderboard.
- Manual adjustments are audited and visible to authorized tenant admins.

## Notifications and Celebrations

Celebration surfaces:
- Web UI achievement toast or panel
- client notification center item
- Telegram notification where enabled
- email/push notification where configured later
- admin dashboard highlight for operational outcomes

Celebration rules:
- Celebrations are short, localized, and tenant-branded.
- Users can reduce or disable non-essential gamification notifications.
- Quiet hours and channel preferences apply.
- Repeated achievements respect frequency caps.
- High-animation celebrations must support reduced-motion preferences.
- Celebration copy must not shame users or pressure them into purchases.

Notification examples:
- `You earned {points} {pointName}.`
- `Achievement unlocked: {achievementName}.`
- `You completed {challengeName}.`
- `You are {remainingCount} visits away from {rewardName}.`
- `Your {pointName} expire on {date}.`

## Anti-Abuse Rules

Abuse prevention concerns:
- duplicate attendance or booking events
- repeated cancellation/rebooking loops
- referral self-abuse
- manual adjustment misuse
- payment reversal after reward grant
- automation or bot-like engagement
- leaderboard manipulation

Controls:
- idempotency by source event/reference
- per-rule cooldowns and daily/weekly caps
- pending states for uncertain source workflows
- reversal policies for cancellations/refunds
- referral eligibility checks
- admin adjustment audit
- anomaly metrics and review queues for suspicious patterns

Security and abuse rules:
- Rewards with financial impact require application-level authorization and audit.
- Tenant admins can configure caps within platform-defined safety limits.
- Platform support can inspect abuse signals only through audited cross-tenant access.
- Public UI must not reveal abuse flags to other participants.

## Analytics and Engagement Metrics

Tenant analytics may include:
- active participants
- earned/spent/expired points
- reward redemption rate
- challenge participation and completion
- achievement unlock rate
- streak retention
- notification engagement
- leaderboard opt-in rate
- abuse/anomaly counts
- module contribution by source event type

Analytics rules:
- Analytics are tenant-scoped.
- Participant-level analytics require tenant role authorization.
- Aggregates should not expose private data for small groups where privacy risk exists.
- Metrics distinguish created, pending, completed, reversed, expired, and failed outcomes.
- Analytics should support product review without turning gamification into the source of domain truth.

## Module Integration Model

| Source module | Example source signal | Gamification outcome |
|---|---|---|
| Booking | Booking confirmed/cancelled/completed. | Booking progress, cancellation reversal, challenge progress. |
| Attendance | Attendance marked. | Visit points, streak progress, achievements. |
| Memberships | Membership activated/renewed. | Loyalty tier progress, renewal reward. |
| Payments | Payment completed/refunded. | Pending reward settlement, reversal. |
| Shop | Order completed/refunded. | Shop engagement points or challenge progress. |
| CRM | Referral or birthday signal. | Referral reward, birthday achievement. |
| Notifications | Delivery/interaction events. | Engagement analytics only, not primary reward truth. |

Integration rules:
- Source modules publish events or expose queries; they do not calculate gamification state.
- Gamification subscribes or reacts through application-level orchestration.
- Each outcome stores source reference and correlation id.
- Failed gamification processing must not roll back the source business workflow unless explicitly designed.

## Follow-Up Implementation Tasks

- Define gamification aggregates, commands, queries, typed errors, and tenant invariants.
- Implement tenant gamification configuration and module enablement.
- Implement point ledger and derived balance queries.
- Implement reward definitions, redemption flow, and reversal policy.
- Implement achievement and badge rules engine.
- Implement challenge progress tracking and completion handling.
- Implement leaderboard read models with privacy modes.
- Implement notification and celebration templates.
- Implement anti-abuse caps, idempotency, and audit hooks.
- Implement tenant analytics read models.
- Add tenant isolation, idempotency, reversal, and abuse-prevention tests.

## References

- `docs/domain/events.md` - event catalog and event contract requirements.
- `docs/domain/commands-and-queries.md` - application command/query ownership.
- `docs/domain/invariants.md` - invariant registry and error-code mapping.
- `docs/architecture/tenant-strategy.md` - tenant-owned data and tenant context rules.
- `docs/architecture/authorization-model.md` - role, scope, and audit-sensitive operation rules.
- `docs/ui/design-policy.md` - celebration, motion, product language, and notification tone.
