# Loyalty, Ranks, and Rewards Experience

Trace IDs: TRC-LOYALTY-001
Related: #354

## Purpose

Define the loyalty experience: tiers/ranks, the reward catalog, earning and unlock rules, expiration/downgrade, anti-abuse, and member-facing surfaces. Loyalty is part of the gamification capability (#439); points/achievements mechanics live there, plan gating in `packaging-pricing-entitlement-ux.md`. This document specifies the loyalty model and UX. Low priority (P3).

## Loyalty & Rank Model

- Members accrue loyalty progress (points) from genuine engagement; thresholds map progress to **tiers/ranks** with names and titles.
- Rank names, thresholds, and which rewards each tier unlocks are **tenant-configurable** (studio settings, `settings-ux.md`); a studio can theme ranks to its brand.
- A member sees their current rank, progress to the next, and the rewards available now vs at higher ranks.

## Earning Rules

- Progress can come from: attendance, completed feedback (#348 — rewards the act, never positive bias), referrals, and other configured actions.
- Each rule has caps/limits to prevent farming; rules are tenant-configurable within platform bounds.

## Reward Catalog & Unlocks

| Reward | Notes |
|---|---|
| Discounts | Unlock a discount on services/shop; applied through the normal payment flow (studio↔client payments), never bypassing it |
| Bonus sessions | Grant an entitlement to a free/bonus session, consumed via booking |
| Priority booking | Earlier access to high-demand slots (booking flow honors the privilege) |
| Special event access | Eligibility for member-only events |
| Referral rewards | Granted to referrer/referee on a qualified referral |

- Rewards are entitlement/role-checked server-side; the catalog shows locked rewards with the rank needed (consistent with the locked-state pattern in `packaging-pricing-entitlement-ux.md`).

## Expiration & Downgrade

- Points/tier may expire or decay on a tenant-configured schedule; downgrade is communicated in advance (notification) and never silently revokes an already-granted, unconsumed reward.

## Anti-Abuse

- Caps per action/period, self-referral and duplicate-account detection, and audit of grants/redemptions (governance model) prevent gaming; suspicious patterns are flagged to the studio, not auto-punished in the UI.

## Member Surfaces & Notifications

- A member loyalty view (in-app, and summarized in Telegram) shows rank, progress, and rewards; rank-up and reward-available events notify via the notification pipeline (`notifications-ux.md`), respecting preferences/quiet hours.

## Integrity

- Rewards recognize genuine participation; the system never sells ranks or pays for positive reviews (ties to the feedback integrity rule in `feedback-reviews-experience.md`).

## Follow-Up Implementation Tasks

- Model tenant-configurable ranks/thresholds and the reward catalog over the gamification capability.
- Implement earning rules (attendance/feedback/referral) with caps and audit.
- Wire reward unlocks into booking (priority/bonus) and payments (discounts) without bypassing those flows.
- Build the member loyalty view + rank-up/reward notifications; add expiration/downgrade with advance notice.

## References

- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/feedback-reviews-experience.md`
- `docs/ui/blueprints/booking-flow-waitlist-availability.md`
- `docs/ui/blueprints/notifications-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/architecture/governance-operating-model.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
