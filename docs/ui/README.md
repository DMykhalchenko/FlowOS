# FlowOS Frontend Documentation — Index

Trace ID: TRC-UI-BLUEPRINT-001 · Related: #320, #1534

**This is the single entry point for FlowOS frontend docs.** The folder is large (~50 files across four layers) and historically duplicated; this index says **which doc is authoritative**, what each is for, and what has been consolidated or archived. Start here, then open the rank-1 doc for your task.

Status legend: ✅ authoritative · ⚠️ partially superseded (valid context, not primary) · 🚧 active brief / WIP · 🗄️ archived (moved to `_archive/`).

## Start here

| Doc | What it answers |
|---|---|
| ✅ [`sitemap.md`](sitemap.md) | Every route, its layout, auth gate, and known issues — the real UI surface. |
| ✅ [`component-canon.md`](component-canon.md) | Display rules for every control/component/icon/avatar (no-fills, boundaries-by-tone, line-fields, dock-keys, segment, calendar, feed-item z2, avatar aura, Solar icons) + Blazor/Razor conventions. Supersedes `_archive/component-catalog.md` and the component sections of `ui-system-spec.md`. |
| ✅ [`page-canon.md`](page-canon.md) | OS shell (top-bar · calendar · nav-dock), the layout law (narrow=sheet / wide=master-detail), navigation-toward, onboarding gate, page archetypes + required states + layout matrix, and the **projection contract** (modules → feed-items). |
| ✅ [`design-tokens.md`](design-tokens.md) | All CSS custom property tokens — washi primitives (paper/sumi/take/…), type scale, spacing, dark overrides, semantic aliases. Source of truth: `radzen-theme.css :root`. Supersedes the token sections of `design-system.md` and `docs/product/design-concept.md`. |

> The canon docs (`component-canon.md`, `page-canon.md`) lock display rules so they stop drifting. They derive from the эталон (`docs/product/` TRC-* + foundation/system docs below) and are tied to architecture-guard tests (`tests/Architecture/.../Web/*`). When this doc and a mockup disagree, the canon doc wins; when the canon is silent, the эталон wins.

## Layer 0 — Foundation (method & research; rarely changes)

| Doc | Trace | Status |
|---|---|---|
| [`ux-foundation.md`](ux-foundation.md) — atomic build order, device matrix, two contracts, test contract, ergonomics | TRC-UX-FOUNDATION-001 | ✅ |
| [`references/ux-foundation-sources.md`](references/ux-foundation-sources.md) — cited research | TRC-UX-FOUNDATION-SOURCES-001 | ✅ |
| `docs/product/design-philosophy.md` — stillness, material depth, restraint | — | ✅ |
| `docs/product/design-method-bias-and-counterweights.md` — method bias guardrails | — | ✅ |

## Layer 1 — Design system (tokens, components, archetypes)

| Doc | Trace | Status |
|---|---|---|
| ✅ [`design-tokens.md`](design-tokens.md) — all CSS tokens, light + dark, semantic aliases | TRC-DESIGN-SYSTEM-001 | ✅ |
| [`ui-system-spec.md`](ui-system-spec.md) — applied washi build system: spacing/radii/type scale, component & page archetypes, breakpoints | TRC-UI-SYSTEM-001 | ✅ (hands-on system spec) |
| [`design-system.md`](design-system.md) — Radzen-vs-custom strategy (token values superseded by design-tokens.md) | TRC-DESIGN-SYSTEM-001 | ⚠️ context only |
| `docs/product/design-concept.md` (+ `design-concept-addendum-palette-logo.md`) — washi palette rationale (token values superseded by design-tokens.md) | — | ⚠️ context only |
| [`icon-system-spec.md`](icon-system-spec.md) — geometric line icons, sizes, required set | TRC-ICON-SYSTEM-001 | ✅ |
| [`brand-mark-wordmark-and-spinner.md`](brand-mark-wordmark-and-spinner.md) | TRC-BRAND-WORDMARK-001 | ✅ |
| [`brand-assets-salvage-map.md`](brand-assets-salvage-map.md) — keep/archive decisions, approved techniques | TRC-UI-BRANDASSETS-SALVAGE-001 | ✅ (decisions) |
| `docs/product/branding.md` — platform vs tenant brand boundaries | TRC-BRANDING-001 | ✅ |

## Layer 2 — Pages, navigation & accessibility

| Doc | Trace | Status |
|---|---|---|
| [`sitemap.md`](sitemap.md) — routes/layouts/auth (authoritative) | TRC-UI-PLAN-001 | ✅ |
| [`page-specifications.md`](page-specifications.md) — per-page behaviour template (required states, page groups) | TRC-UI-BLUEPRINT-001 | ✅ (template; required-states section is the unique content) |
| [`ui-page-map-and-plan.md`](ui-page-map-and-plan.md) — rollout status + known issues (status tracker only; route list superseded by sitemap) | TRC-UI-PLAN-001 | ⚠️ status tracker |
| [`ui-page-element-inventory.md`](ui-page-element-inventory.md) — verified control placement per page/archetype (feeds `analysis/ui-fitness-analysis.md`) | TRC-UI-ELEMENT-INVENTORY-001 | ✅ |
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
| [`analysis/ui-fitness-analysis.md`](analysis/ui-fitness-analysis.md) | 🚧 pending — inventory complete; fitness pass not yet run |

## Archive / declined

| Doc | Status |
|---|---|
| [`_archive/flow-line-system-spec_declined.md`](_archive/flow-line-system-spec_declined.md) | 🗄️ declined — decorative flow-line system; not implemented |
| [`_archive/component-catalog.md`](_archive/component-catalog.md) | 🗄️ superseded — Blazor conventions merged into `component-canon.md §10`; family inventory was a useful list |
| [`_archive/page-specifications.md`](_archive/page-specifications.md) | 🗄️ superseded — required-states merged into `page-canon.md §8`; page inventory moved to `sitemap.md` |

## Consolidation status (#1534)

| Phase | Status |
|---|---|
| 1 — README index + sitemap.md | ✅ done |
| 2 — `component-canon.md` folds component-catalog (Blazor conventions merged, catalog archived) | ✅ done |
| 3 — `page-canon.md` folds page-specifications + element-inventory + layout matrix | ✅ done — required-states section merged into `page-canon.md §8`; `page-specifications.md` superseded |
| 4 — `design-tokens.md` as single token reference | ✅ done |
| 5 — Archive duplicated/stale docs | ✅ done — `component-catalog.md` archived; `design-system.md` marked superseded; `page-specifications.md` superseded and archived |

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
