# Blueprints — cross-cutting feature/area UX

**Status: reference, subordinate to canon.** Each doc here describes a feature flow that spans **multiple pages/surfaces** (booking funnel, scheduling wizard, onboarding journey, billing, Telegram, etc.). They are not the law.

> On any conflict, `../component-canon.md` / `../page-canon.md` / `../design-tokens.md` win. A blueprint may only *apply* canon, never redefine it. Single-page specs do **not** live here — they dissolve into `../pages/<route>/spec.md`.

Each blueprint should carry an `Applies canon:` line naming the canon rules it inherits.

Contents (18): booking-flow-waitlist-availability · scheduling-wizard-and-event-calendar-blueprint · calendar-hoteling-spec · public-storefront-discovery-ux · onboarding-first-run-blueprint · settings-ux · platform-admin-console-ux · privacy-consent-legal-ux · notifications-ux · cross-channel-experience · telegram-experience · billing-subscription-ux · packaging-pricing-entitlement-ux · reporting-bi-experience · feedback-reviews-experience · gamification-framework · loyalty-rewards-experience · mobile-pwa-experience

## Reconciliation banners — read the banner before taking a task from a blueprint

A blueprint is a **design record**, and the older ones describe routes and models FlowOS did not build. Five carry a dated ⚠ banner naming exactly what diverged; **absence of a banner is not evidence a document is current** — it may only mean nobody has checked it yet (that was the defect fixed in #3660).

| Blueprint | Banner |
|---|---|
| `onboarding-first-run-blueprint.md` | ⚠ 2026-07-16 (#2854) — the `/admin/setup` wizard and the tenant setup-state model are **superseded** |
| `scheduling-wizard-and-event-calendar-blueprint.md` | ⚠ 2026-07-16 (epic #2845) — Part A's 8-step wizard is **superseded** by the feed; domain tables stale |
| `booking-flow-waitlist-availability.md` | ⚠ 2026-08-10 (#3660) — every `/app/…` route was never built; client booking shipped as feed sheets |
| `telegram-experience.md` | ⚠ 2026-08-10 (#3660) — command surface, template keys and the linking route are not what shipped |
| `cross-channel-experience.md` | ⚠ 2026-08-10 (#3660) — two of three deep-link routes do not exist; no in-chat tenant selection |
| `gamification-framework.md` | ✅ 2026-08-10 (#3660) — the «Щаблі»/leaderboard flag is **resolved**: RES-007 removed the *trust* tiers, not client achievements |
