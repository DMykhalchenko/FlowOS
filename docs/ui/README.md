# FlowOS Frontend Documentation — Index

Trace ID: TRC-UI-BLUEPRINT-001 · Related: #320, #1534

**This is the single entry point for FlowOS frontend docs.** The folder is large (~50 files across four layers) and historically duplicated; this index says **which doc is authoritative**, what each is for, and what is being consolidated or archived. Start here, then open the rank-1 doc for your task.

Status legend: ✅ authoritative · ⚠️ to-consolidate (content duplicated elsewhere) · 🚧 active brief / WIP · 🗄️ archive candidate (superseded/declined).

## Start here

| Doc | What it answers |
|---|---|
| ✅ [`sitemap.md`](sitemap.md) | Every route, its layout, auth gate, and known issues — the real UI surface. |
| ✅ [`component-canon.md`](component-canon.md) | Display rules for every control/component/icon/avatar (no-fills, boundaries-by-tone, line-fields, dock-keys, segment, calendar, feed-item z2, avatar aura, Solar icons) — derived from the эталon, with guard linkage. Supersedes `component-catalog.md` + the component sections of `ui-system-spec.md`. |
| ✅ [`page-canon.md`](page-canon.md) | OS shell (top-bar · calendar · nav-dock), the layout law (narrow=sheet / wide=master-detail), navigation-toward, onboarding gate, page archetypes + required states + layout matrix, and the **projection contract** (modules → feed-items). |

> The two canon docs (`component-canon.md`, `page-canon.md`) are the place where display rules are **locked** (so they stop drifting), tied to the architecture-guard tests (`tests/Architecture/.../Web/*`). They derive from the эталon (`docs/product/` TRC-* + foundation/system docs below) and supersede the scattered component/page sections for display rules.

## Layer 0 — Foundation (method & research; rarely changes)

| Doc | Trace | Status |
|---|---|---|
| [`ux-foundation.md`](ux-foundation.md) — atomic build order, device matrix, two contracts, test contract, ergonomics | TRC-UX-FOUNDATION-001 | ✅ |
| [`references/ux-foundation-sources.md`](references/ux-foundation-sources.md) — cited research | TRC-UX-FOUNDATION-SOURCES-001 | ✅ |
| `docs/product/design-philosophy.md` — stillness, material depth, restraint | — | ✅ |
| `docs/product/design-method-bias-and-counterweights.md` — method bias guardrails | — | ✅ |

## Layer 1 — Design system (tokens, components, archetypes)

> ⚠️ Token/component values are currently split across `design-system.md`, `design-concept.md`, `ui-system-spec.md`, and `radzen-theme.css`. Authoritative runtime tokens live in **`src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css`** (`:root`). These will be consolidated into `design-tokens.md` + `component-canon.md`.

| Doc | Trace | Status |
|---|---|---|
| [`ui-system-spec.md`](ui-system-spec.md) — applied washi build system: spacing/radii/type scale, component & page archetypes, breakpoints | TRC-UI-SYSTEM-001 | ✅ (hands-on system spec) |
| [`design-system.md`](design-system.md) — token names, Radzen-vs-custom strategy | TRC-DESIGN-SYSTEM-001 | ⚠️ → design-tokens |
| `docs/product/design-concept.md` (+ `design-concept-addendum-palette-logo.md`) — washi palette & token values | — | ⚠️ → design-tokens |
| [`icon-system-spec.md`](icon-system-spec.md) — geometric line icons, sizes, required set | TRC-ICON-SYSTEM-001 | ✅ |
| [`component-catalog.md`](component-catalog.md) — component family inventory + state contract | TRC-UI-BLUEPRINT-001 | ⚠️ → component-canon |
| [`brand-mark-wordmark-and-spinner.md`](brand-mark-wordmark-and-spinner.md) | TRC-BRAND-WORDMARK-001 | ✅ |
| [`brand-assets-salvage-map.md`](brand-assets-salvage-map.md) — keep/archive decisions, approved techniques | TRC-UI-BRANDASSETS-SALVAGE-001 | ✅ (decisions) |
| `docs/product/branding.md` — platform vs tenant brand boundaries | TRC-BRANDING-001 | ✅ |

## Layer 2 — Pages, navigation & accessibility

| Doc | Trace | Status |
|---|---|---|
| [`sitemap.md`](sitemap.md) — routes/layouts/auth (authoritative) | TRC-UI-PLAN-001 | ✅ |
| [`page-specifications.md`](page-specifications.md) — per-page behaviour template (required states) | TRC-UI-BLUEPRINT-001 | ✅ (template) → page-canon |
| [`ui-page-map-and-plan.md`](ui-page-map-and-plan.md) — rollout status + known issues | TRC-UI-PLAN-001 | ⚠️ status tracker; route list superseded by sitemap |
| [`ui-page-element-inventory.md`](ui-page-element-inventory.md) — control placement per page group | TRC-UI-ELEMENT-INVENTORY-001 | ✅ → page-canon |
| [`information-architecture.md`](information-architecture.md) — IA (UI translation of TRC-UX-IA-001) | TRC-UI-BLUEPRINT-001 | ✅ |
| [`mobile-navigation.md`](mobile-navigation.md) — icon rail + drawer / bottom nav | TRC-UI-MOBILE-NAV-001 | ✅ |
| [`accessibility-responsive.md`](accessibility-responsive.md) — a11y + responsive baseline | TRC-UI-BLUEPRINT-001 | ✅ |
| [`frontend-architecture-and-client-experience.md`](frontend-architecture-and-client-experience.md) — interaction/validation/motion/client-state patterns | — | ✅ |
| [`data-access-patterns.md`](data-access-patterns.md) — UI state & data-access patterns | — | ✅ |
| [`loading-and-progress-spec.md`](loading-and-progress-spec.md) | TRC-UI-LOADING-001 | ✅ |

## Layer 3 — Feature / area UX blueprints

| Area | Doc |
|---|---|
| Auth & authorization | [`authentication-authorization.md`](authentication-authorization.md) |
| Booking / waitlist / availability | [`booking-flow-waitlist-availability.md`](booking-flow-waitlist-availability.md) |
| Scheduling wizard & event calendar | [`scheduling-wizard-and-event-calendar-blueprint.md`](scheduling-wizard-and-event-calendar-blueprint.md) |
| Admin calendar & hoteling | [`calendar-hoteling-spec.md`](calendar-hoteling-spec.md) |
| Content hub & tenant public site | [`content-hub-ux-blueprint.md`](content-hub-ux-blueprint.md) |
| Content engagement (feed/blogs/articles) | [`content-engagement-experience.md`](content-engagement-experience.md) |
| Knowledge progression / learning paths | [`knowledge-progression-experience.md`](knowledge-progression-experience.md) |
| Public storefront & discovery | [`public-storefront-discovery-ux.md`](public-storefront-discovery-ux.md) |
| Practitioner public page | [`practitioner-public-page-spec.md`](practitioner-public-page-spec.md) |
| Landing page | [`landing-page-blueprint.md`](landing-page-blueprint.md) |
| Onboarding & first-run | [`onboarding-first-run-blueprint.md`](onboarding-first-run-blueprint.md) |
| Industry templates & presets | [`industry-templates-presets.md`](industry-templates-presets.md) |
| Settings (account + studio) | [`settings-ux.md`](settings-ux.md) |
| Platform admin console | [`platform-admin-console-ux.md`](platform-admin-console-ux.md) |
| Privacy / consent / legal | [`privacy-consent-legal-ux.md`](privacy-consent-legal-ux.md) |
| Notifications & preferences | [`notifications-ux.md`](notifications-ux.md) |
| Cross-channel (Web/Telegram) | [`cross-channel-experience.md`](cross-channel-experience.md) |
| Telegram conversational UX | [`telegram-experience.md`](telegram-experience.md) |
| Billing & subscription | [`billing-subscription-ux.md`](billing-subscription-ux.md) |
| Packaging / pricing / entitlement | [`packaging-pricing-entitlement-ux.md`](packaging-pricing-entitlement-ux.md) |
| Reporting & BI | [`reporting-bi-experience.md`](reporting-bi-experience.md) |
| Feedback & reviews | [`feedback-reviews-experience.md`](feedback-reviews-experience.md) |
| Gamification framework | [`gamification-framework.md`](gamification-framework.md) |
| Loyalty / ranks / rewards | [`loyalty-rewards-experience.md`](loyalty-rewards-experience.md) |
| Mobile & PWA | [`mobile-pwa-experience.md`](mobile-pwa-experience.md) |

## Layer 4 — Active briefs, audits & analysis (time-boxed)

| Doc | Status |
|---|---|
| [`landing-modernization-fix-brief.md`](landing-modernization-fix-brief.md) | 🚧 |
| [`ui-forms-fix-brief.md`](ui-forms-fix-brief.md) | 🚧 |
| [`ui-normalization-and-feed-plan.md`](ui-normalization-and-feed-plan.md) | 🚧 |
| [`analysis/ui-fitness-analysis.md`](analysis/ui-fitness-analysis.md) | 🚧 |

## Archive / declined

| Doc | Status |
|---|---|
| [`_archive/flow-line-system-spec_declined.md`](_archive/flow-line-system-spec_declined.md) | 🗄️ declined (decorative flow-line system; not implemented) |
| [`_mockups-index.md`](_mockups-index.md) | 🗄️ internal mockup inventory |

## Consolidation plan (#1534 and follow-ups)

1. **Phase 1 (this task):** this index + `sitemap.md`.
2. **component-canon.md** — fold `component-catalog.md` + the component rows of `ui-system-spec.md` into one build table; mark those sections superseded.
3. **page-canon.md** — fold `page-specifications.md` (template) + `ui-page-element-inventory.md` + layout matrix + role→visibility; demote `ui-page-map-and-plan.md` to a pure status tracker.
4. **design-tokens.md** — single token reference (names + light/dark values + intent) sourced from `radzen-theme.css`; mark the token sections of `design-system.md` / `design-concept.md` superseded.
5. **Archive** duplicated/stale docs once their content has a new home. Stale decisions to verify against code: deprecated Щаблі/numeric trust badges, gamification leaderboard, declined flow-line.

---

## Documentation ownership (external sources stay authoritative)

UI docs are implementation-facing; product/architecture sources own product intent, tenant rules, authorization, and domain behaviour.

| Area | Source |
|---|---|
| Personas & journeys | `docs/product/personas-human-first.md` |
| Product IA & route groups | `docs/product/information-architecture.md` |
| Brand & visual assets | `docs/product/branding.md` |
| Authorization policy (server) | `docs/architecture/*` + `AuthorizationPolicies` in code |

## Blueprint rules (still in force)

- UI pages call application/API contracts; they contain no business rules.
- Tenant-owned UI data is scoped by active tenant context and must not be cached globally.
- **Navigation visibility is not authorization** — direct routes still require server-side policy checks.
- Public website components are custom and tenant-branded; admin/client areas use FlowOS-wrapped Radzen where appropriate.
- New page/component docs must state: route, purpose, primary actions, states, data dependencies, permissions, and follow-up tasks.
