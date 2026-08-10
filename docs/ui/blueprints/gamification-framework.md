# Gamification, Rewards, and Engagement Framework

Trace IDs: TRC-UI-GAMIFICATION-001
Related: #330, #439

---

## ✅ Reconciliation — 2026-08-10 (#3660): this framework is NOT superseded

The blueprints README flagged this document for verification against the deprecated **«Щаблі» / numeric-leaderboard** decisions. That verification was done in `docs/ui/pages/admin/gamification/spec.md` (#2506, epic #2473) and is **resolved in this document's favour**:

- **RES-007 («Trust ≠ Mastery», `docs/product/trust-mechanism-spec.md`) removed the *trust tiers*** — Намір→Учень→Практик→Майстер→Наставник — from the **Довіра** mechanism, together with the public trust badge (decision-log DEC-026 annotation, M7). That is the **trust ledger**: a different module, a different concept from a client's studio achievements. The two share no aggregate and no code. Client gamification stays live and documented (`docs/domain/gamification.md`), wired to real triggers (`GamificationTriggerService`, fired from the booking and attendance endpoints).
- **No leaderboard ever rendered.** `GetLeaderboardQuery` exists in the module, but its only consumer is an HTTP endpoint (`GamificationPointsEndpoints`). §Leaderboards & Privacy below is therefore an unbuilt design, not a shipped surface — treat it as a proposal.

One shipped fact this document predates: **`/admin/gamification` is no longer a screen.** It is a redirect to `/me/feed?group=achievements`, and achievements are a feed cell («Досягнення», page-canon §6). The per-client achievement history has no home yet and is queued for the `/admin/crm` fold. Tenant configuration of mechanics (§Tenant-Level Configuration) is likewise unbuilt.

## Purpose

Define the gamification framework — the building blocks (points, levels, badges, achievements, streaks, challenges, leaderboards), tenant configuration, celebration, anti-abuse, and engagement analytics — that downstream experiences build on. Loyalty/ranks/rewards (`loyalty-rewards-experience.md` #354), feedback rewards (`feedback-reviews-experience.md` #348), and knowledge progression (#355 — its UI blueprint is retired to `_archive/ui/knowledge-progression-experience.md` at the repo root and is not maintained; the live definition is `docs/domain/bounded-contexts.md` §Learning Paths) are **consumers** of this framework. This document defines the model and UX; the implementation capability is #439.

## Principles

- **Reward genuine engagement, never vanity or pay-to-win:** no buying ranks/points, no rewarding positive reviews (integrity, ties to feedback #348).
- **Tenant opt-in & configurable:** gamification is off by default and configured per studio (`settings-ux.md`); entitlement-gated by plan (`packaging-pricing-entitlement-ux.md`).
- **Healthy, not manipulative:** no dark patterns or compulsive loops; celebrations are pleasant and skippable; respects `prefers-reduced-motion`.
- **Server-authoritative & auditable:** points/awards are computed and stored server-side; all grants are audited (governance model). The UI reflects state, never decides it.

## Building Blocks

| Block | Definition |
|---|---|
| Points / XP | Numeric progress earned from configured actions; the base currency of progression |
| Levels | Thresholds over cumulative XP (names/thresholds tenant-configurable) |
| Badges | Discrete visual marks for milestones |
| Achievements | Named accomplishments (one-time or repeatable) with criteria |
| Streaks | Consecutive-activity counters (e.g. weekly attendance) with grace rules |
| Challenges | Time-boxed goals (individual or group) with completion rewards |
| Leaderboards | Opt-in ranked views, tenant-scoped, with privacy controls |

- Downstream specs map these to product meaning: **loyalty** maps XP→tiers/ranks and defines the reward catalog (#354); **knowledge progression** uses achievements for unlocks (#355); **feedback** grants points for participation (#348).

## Earning Rules (sources)

- Configurable per tenant: attendance, completed bookings, feedback submitted, referrals, content/learning completion, challenge completion. Each rule has caps/limits.

## Rewards Framework

- Points/levels can unlock rewards; the **reward catalog, tiers, and redemption** are owned by `loyalty-rewards-experience.md` (#354). This framework provides the earning/progression substrate; loyalty provides the "what you get".

## Tenant-Level Configuration

- A studio enables/disables mechanics (points, badges, streaks, challenges, leaderboards), names levels/ranks, sets thresholds and earning rules, and chooses whether leaderboards are public to members — all within platform bounds (`settings-ux.md`).

## Notification & Celebration Framework

- Earning a badge/achievement, leveling up, or completing a challenge triggers a celebration: an in-app moment (brief, non-blocking, reduced-motion aware per `frontend-architecture-and-client-experience.md`) and an optional notification via the pipeline (`notifications-ux.md`, respecting preferences/quiet hours) including Telegram.
- Celebrations never block the next action and are never required to dismiss to continue.

## Leaderboards & Privacy

- Leaderboards are opt-in for members and tenant-scoped; a member can stay off public boards. No cross-tenant ranking; display names follow the member's privacy choices (`privacy-consent-legal-ux.md`).

## Anti-Abuse

- Per-action/period caps, duplicate-account and self-referral detection, idempotent grant processing (no double-award on retries), and an audit of every grant/redemption; suspicious patterns are flagged to the studio rather than auto-punished in the UI.

## Engagement Analytics

- Engagement metrics (active streaks, achievement completion, challenge participation, point velocity) feed the studio reporting experience (`reporting-bi-experience.md` #347); platform/growth analytics stay separate.

## Follow-Up Implementation Tasks

- Implement the points/level/badge/achievement/streak/challenge primitives (server-authoritative, idempotent, audited) as the gamification capability (#439).
- Build tenant configuration (mechanics on/off, names, thresholds, earning rules, leaderboard visibility).
- Build the celebration + notification surface (reduced-motion, quiet-hours aware) and opt-in leaderboards.
- Expose engagement metrics to reporting; enforce anti-abuse caps + audit.

## References

- `docs/ui/blueprints/loyalty-rewards-experience.md`
- `docs/ui/blueprints/feedback-reviews-experience.md`
- `docs/domain/bounded-contexts.md` §Learning Paths — replaces the retired `_archive/ui/knowledge-progression-experience.md` (still on disk at the repo root, but unmaintained; blueprints must not cite `_archive/`)
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/notifications-ux.md`
- `docs/ui/blueprints/reporting-bi-experience.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
