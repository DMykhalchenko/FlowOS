# FlowOS docs/ui — Consolidation & Structuring Plan

Source: detailed per-file audit of ~45 docs (4 parallel analyzers), 2026-06-27.
Criterion for **Confirmed**: backed by an enforceable source (guard test / `radzen-theme.css` / `@page` sitemap / эталон TRC in `docs/product`) AND matches current code.

## Target structure

```
docs/ui/
  README.md                       ← map; lists ONLY canon + folder pointers
  ── CANON (root, locked, guard-enforced) ──
  ux-foundation.md
  design-tokens.md                ← generated from radzen-theme.css :root
  component-canon.md
  page-canon.md
  sitemap.md                      ← generated from @page
  icon-system-spec.md
  contracts/                      ← cross-cutting locked rules (not the visual canon)
  pages/                          ← per-route spec.md + mockup.html  (+ ARCHETYPES.md)
  blueprints/                     ← cross-cutting feature flows, subordinate to canon
  _drafts/                        ← time-boxed briefs / audits / speculative P3
  _archive/                       ← superseded
```

## Disposition by file

### CANON — lock at root (6)
| File | Action |
|---|---|
| ux-foundation.md | Lock. Fix stale refs (component-catalog→component-canon). |
| design-tokens.md | Lock. **Confirmed** (values verified vs radzen-theme.css). Make generated; add `Last verified` stamp. |
| component-canon.md | Lock. **Remove deprecated**: tier-trust/Щаблі row (RES-007), mark ouroboros ring "future". Guards already in tests/Architecture. |
| page-canon.md | Lock. Formalize §10 as guards: layout-by-CSS, nav-dock = 3, ban `if(IsMobile)`. |
| sitemap.md | Lock + **regenerate**: ~10 routes exist in code but missing (practitioner/calendar, /practitioner/venues, /practitioner/payments, /me/event/{id}, /me/reflection/{id}, /account/settings/appearance, /account/tenant-unavailable, /admin/crm/{id}). Guard route↔doc. |
| icon-system-spec.md | Lock style/optical-tier rules. Split build-approach §6–7 → _drafts. |

### CONTRACTS — cross-cutting, locked → contracts/ (9)
| File | Action |
|---|---|
| authentication-authorization.md | Lock (foundational; reclassified from blueprint). |
| information-architecture.md | Lock. Link from page-canon §1. Dedupe nav-visibility vs page-canon §3. |
| accessibility-responsive.md | Lock. Add guards: 44px tap target, AA contrast both themes. Split testing → TESTING.md. |
| mobile-navigation.md | Lock (amendment 2026-06-10 drops rail, drawer-only). |
| frontend-architecture-and-client-experience.md | Lock. Follow-ups → P2 issues. |
| data-access-patterns.md | Lock. Helpers/tests → issues. |
| loading-and-progress-spec.md | Lock (TRC-UI-LOADING-001). Build Flow primitives. |
| design-policy.md (← design-system.md, REDUCED) | Keep ONLY: Radzen-vs-custom strategy, message standards, product language, localization, a11y floor. Token/typography/spacing/color sections → archive (superseded by design-tokens). Landing-motion → _drafts. |
| archetypes-and-responsive.md (← ui-system-spec.md, REDUCED) | Keep ONLY: page archetypes §4, responsive §5, theme §6, decorative §3.6. **Fix bug**: §1.1 says `--sp-*`, source uses `--space-*` (root cause of MediaLibrary orphan tokens). Token tables → design-tokens. Icon §2 → delete (superseded). |

### BLUEPRINTS — cross-cutting feature flows → blueprints/ (16)
booking-flow-waitlist-availability · scheduling-wizard-and-event-calendar-blueprint · calendar-hoteling-spec · public-storefront-discovery-ux · onboarding-first-run-blueprint · settings-ux · platform-admin-console-ux · privacy-consent-legal-ux · notifications-ux · cross-channel-experience · telegram-experience · billing-subscription-ux · packaging-pricing-entitlement-ux · reporting-bi-experience · feedback-reviews-experience · gamification-framework (**FLAG**: reconcile vs deprecated Щаблі/numeric-leaderboard) · loyalty-rewards-experience
> Each gets a header banner: "Reference blueprint — subordinate to canon; on conflict, page-/component-canon wins." Add an explicit "Applies canon: …" line.

### PAGES-TREE — dissolve into per-page spec.md (4)
| File | Target |
|---|---|
| landing-page-blueprint.md | pages/index/spec.md  (`/`) |
| practitioner-public-page-spec.md | pages/p/[slug]/spec.md  (**Confirmed**, recent, trust-boundary enforced) |
| content-hub-ux-blueprint.md | admin parts → pages/admin/content/{list,editor,instructors}/spec.md. Public routes **blocked** on decision #4 → stays partly blueprint. |
| ui-page-element-inventory.md | per-page inventory tables → pages/<route>/spec.md; archetype element-sets → pages/ARCHETYPES.md. |

### DRAFTS — time-boxed / speculative → _drafts/ (8)
landing-modernization-fix-brief (open) · ui-forms-fix-brief (open, Epic #838) · ui-normalization-and-feed-plan (phases 7–8 open) · analysis/ui-fitness-analysis (pending) · content-engagement-experience (P3) · knowledge-progression-experience (P3) · industry-templates-presets (future) · brand-assets-salvage-map (audit trail; archive once salvage items 1–7 extracted) · brand-mark spinner section · icon build-approach section

### ARCHIVE / DELETE (2)
| File | Action |
|---|---|
| page-specifications.md | DELETE/redirect — 566-byte stub; content already in page-canon §8 + sitemap; predecessor already archived. |
| ui-page-map-and-plan.md | ARCHIVE — route/status/GAP superseded. Preserve ONLY the epic-sequencing rationale (why foundation→auth→tenant→admin) as _drafts/epic-sequencing-rationale.md if next cycle needs it. |

## Cross-cutting findings (the drift, with evidence)
1. **Token-naming bug** `--sp-*` (ui-system-spec) vs `--space-*` (radzen-theme + design-tokens) → root cause of MediaLibraryPage orphan tokens in the live scan. A page followed a doc that disagreed with the token source.
2. **Sitemap stale** ~10 routes; route lists duplicated across sitemap / ui-page-map / element-inventory.
3. **Deprecated content still in "canon"**: tier-trust/Щаблі row + ouroboros ring in component-canon; gamification blueprint may describe the declined numeric leaderboard.
4. **Duplication hotspots**: routes (3 files), reduced-motion (frontend-arch/accessibility/loading), tenant-scoping (data-access/frontend-arch), typography/spacing (design-system/ui-system-spec/design-tokens).
5. **Open decisions blocking pages**: content-hub public routing #4; booking route divergence O-1 (`/book` vs `/me/bookings`); calendar-hoteling new `/spaces` routes not in sitemap.

## Confirmed-now vs backlog
- **Confirmed → lock immediately**: ux-foundation, design-tokens, component-canon (minus deprecated), page-canon, sitemap (after route refresh), icon style, authentication-authorization, practitioner-public-page, landing-page.
- **Backlog (discuss, then resolve)**: content-hub routing #4 · booking O-1 · gamification-vs-Щаблі · 10 missing sitemap routes · `--sp-*`→`--space-*` · tier-trust/ouroboros cleanup · 33 orphan tokens triage (promote vs replace).
