# FlowOS Frontend Documentation — Index

Trace ID: TRC-UI-BLUEPRINT-001 · Related: #320, #1534

**Single entry point for FlowOS frontend docs.** The folder is now split into a small locked **canon** at the root plus four purpose-folders. This index says which doc is authoritative and where each kind of doc lives. Start here, then open the rank-1 doc for your task.

> **Finding a component's or page's canon (do this BEFORE any `src/Web/**` change — AGENTS.md hard gate):** a component → `components/<Name>/{spec.md, mockup.html}`; a route/page → `pages/<route>/{spec.md, mockup.html}`; plus the relevant section of `component-canon.md` / `page-canon.md` and any brand-mark source asset under `components/FlowWordmark/brand/` the spec cites. `flowos canon <component|route>` surfaces these paths. If the design changes, update the canon **spec-first**; never invent a parallel mockup.

Status legend: ✅ authoritative · ⚠️ partially superseded (awaiting surgery) · 🚧 draft/WIP · 🗄️ archived.

## Folder map

| Location | What lives here |
|---|---|
| **`/` (root)** | The locked **canon** — the law, guard-enforced. |
| **`contracts/`** | Cross-cutting locked rules that aren't the visual canon (auth, IA, a11y, mobile-nav, motion, data, loading). |
| **`pages/`** | Per-route page specs — each `pages/<route>/` holds `spec.md` + `mockup.html`. Mirrors `@page` routes. |
| **`blueprints/`** | Cross-cutting feature flows (booking, scheduling, onboarding…). Reference, **subordinate to canon**. |
| **`_drafts/`** | Time-boxed briefs, audits, speculative P3 specs, and the consolidation plan. Not authoritative. |
| **`_archive/`** | Superseded / declined. |

## Start here — the CANON (root, locked)

| Doc | What it answers |
|---|---|
| ✅ [`sitemap.md`](sitemap.md) | Every route, layout, auth gate — generated from `@page`. *(Pending: ~10 routes to re-sync.)* |
| ✅ [`component-canon.md`](component-canon.md) | Display rules for every control/component/icon/avatar + Blazor conventions. Tied to `tests/Architecture/.../Web/*`. |
| ✅ [`page-canon.md`](page-canon.md) | OS shell, layout law (narrow=sheet / wide=master-detail), navigation-toward, onboarding gate, archetypes, required states, projection contract. |
| ✅ [`design-tokens.md`](design-tokens.md) | All CSS custom-property tokens. Source of truth: `radzen-theme.css :root` (values verified 2026-06-27). |
| ✅ [`ux-foundation.md`](ux-foundation.md) | Method: atomic build order, device matrix, two contracts, test contract, ergonomics. |
| ✅ [`icon-system-spec.md`](icon-system-spec.md) | Icon style + optical-size tiers + required set. |

> Canon locks display rules so they stop drifting. When this index and a mockup disagree, canon wins; when canon is silent, the эталон (`docs/product/` TRC-*) wins.

> `contracts/information-architecture.md` was removed (dead — described a `/app/*`/`/book/*`/`/platform/*` shell model that no longer exists). Ratified IA/navigation lives in `page-canon.md` §6a (shell, dock, settings ring) and `docs/product/information-architecture-and-navigation.md` (TRC-IA-NAV-001).

## Contracts — [`contracts/`](contracts/)

Cross-cutting, locked, but not the visual canon. See [`contracts/README.md`](contracts/README.md):

| Doc | Scope |
|---|---|
| [`authentication-authorization.md`](contracts/authentication-authorization.md) | Session UX, permission-visibility boundary, tenant context. |
| [`accessibility-responsive.md`](contracts/accessibility-responsive.md) | WCAG 2.1 AA, 44px targets, breakpoints. |
| [`mobile-navigation.md`](contracts/mobile-navigation.md) | MainLayout mobile drawer (rail dropped 2026-06-10). |
| [`frontend-architecture-and-client-experience.md`](contracts/frontend-architecture-and-client-experience.md) | Interaction/validation/motion/client-state patterns. |
| [`data-access-patterns.md`](contracts/data-access-patterns.md) | UI data access, pagination, caching, tenant-scoping. |
| [`loading-and-progress-spec.md`](contracts/loading-and-progress-spec.md) | Loading/spinner/skeleton UX (TRC-UI-LOADING-001). |

## Pages — [`pages/`](pages/)

Per-route specs (`pages/<route>/spec.md` + `mockup.html`), route-mirrored. See [`pages/README.md`](pages/README.md) and [`pages/ARCHETYPES.md`](pages/ARCHETYPES.md). **Dissolved:** `/` → [`pages/index/`](pages/index/spec.md); `/p/{slug}` → `pages/p/[slug]/`; `/admin/content/*` → [`pages/admin/content/`](pages/admin/content/spec.md). Remaining route folders fill in as each page gets its washi pass.

## Blueprints — [`blueprints/`](blueprints/)

18 cross-cutting feature flows, subordinate to canon. See [`blueprints/README.md`](blueprints/README.md).

## Drafts — [`_drafts/`](_drafts/)

Open briefs and speculative specs still pending resolution. See [`_drafts/README.md`](_drafts/README.md).

## System docs (root)

- ✅ [`design-policy.md`](design-policy.md) — Radzen-vs-custom strategy, component principles, product language, message standards, localization (token values now in `design-tokens.md`).
- ✅ [`archetypes.md`](archetypes.md) — page archetypes, responsive rules, theme switching, decorative elements (tokens/icons/component-values moved out; `--sp-*` → `--space-*` bug removed).
- [`brand-mark-wordmark-and-spinner.md`](brand-mark-wordmark-and-spinner.md) — logo geometry is canon; spinner section is an open draft (split in Phase 3).

---

## Documentation ownership (external sources stay authoritative)

| Area | Source |
|---|---|
| Personas & journeys | `docs/product/personas-human-first.md` |
| Product IA & route groups | `docs/product/information-architecture.md` |
| Brand & visual assets | `docs/product/branding.md` |
| Authorization policy (server) | `docs/architecture/*` + `AuthorizationPolicies` in code |

## Blueprint rules (still in force)

- UI pages call application/API contracts; they contain no business rules.
- Tenant-owned UI data is scoped by active tenant context; never cached globally.
- **Navigation visibility is not authorization** — direct routes still require server-side policy checks.
- Public website components are custom and tenant-branded; admin/client areas use FlowOS-wrapped Radzen where appropriate.

## Consolidation status

| Pass | Status |
|---|---|
| #1534 (phases 1–5) — canon docs, archive duplicates | ✅ done |
| **This pass — folder split** (canon at root; `contracts/ pages/ blueprints/ _drafts/`) | 🚧 in progress |
| Phase 1 — move blueprints/drafts/archive out of root | ✅ done |
| Phase 2 — contracts → `contracts/`; reduce design-system→`design-policy`, ui-system-spec→`archetypes` | ✅ done |
| Phase 3 — dissolve page docs into `pages/<route>/`; regen sitemap | ✅ landing, practitioner-public, content-hub dissolved; sitemap +9 routes (77 total); ARCHETYPES added; element-inventory → drafts |
| Phase 4 — guard tests + doc-lint | ✅ token-allowlist (baseline 0), page-spec↔route, docs-ui-link, nav-dock=3 guards green |
