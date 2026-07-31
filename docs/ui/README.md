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
| _(relocated)_ | Drafts and archived UI docs moved **out of `docs/`** to the repo-root `/_archive` (`_archive/ui-drafts/`, `_archive/ui/`) so they no longer compete with the live canon in the maps. Not authoritative — see [`/_archive/README.md`](../../_archive/README.md). |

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

## Canon coverage — which components get their own spec

**Not every `.razor` file gets a `components/<Name>/` folder, and the absence of one must not be ambiguous.** Before this rule was written (#2442, 2026-07-11), "no folder" meant *either* "governed by a page/canon § elsewhere" *or* "we forgot" — indistinguishable, which is how a component family can ship with no canon at all (it did: the item-open detail sheets, #2441). The rule:

| Kind | Gets a `components/<Name>/spec.md`? | Governed by |
|---|---|---|
| **Reusable component with its own behaviour, states or API** (`FlowCard`, `FlowRing`, `EventDetail`, `CreateMenu`, `SettingsShell`…) | **Yes** — spec always; `mockup.html` only when the visual is not already pinned by the § it obeys (a form primitive that just follows §4a's line-field law needs no redundant mockup). | its own spec + the cited § |
| **A member of a component family** (the item-open detail sheets: `EventDetail` · `StudentDetail` · `SpaceDetail` · `PaymentDetail` · `DebtDetail`) | **Yes** — each member, and the family law lives in the § (component-canon §6b), not copied into each spec. | component-canon §6b |
| **Layout** (`MainLayout`, `StudentMeLayout`, `AccountLayout`, `LandingLayout`, the gate layouts) | **No.** A layout renders the shell, and the shell **is** the law. | page-canon §1 (top-bar + nav-dock) / §2 (layout law) |
| **Settings category body** (`Settings/*Body`) | **No.** A body is a list of line-rows inside `SettingsShell`; it has no display law of its own. Its *content* belongs to the settings page spec. | page-canon §5a + [`components/SettingsShell`](components/SettingsShell/spec.md) |
| **Page** (`Components/Pages/**`) | **No** — pages live in [`pages/<route>/`](pages/), not `components/`. | its page spec |
| **Vocabulary concept with no single type** (`FlowFeedItem` — the z2 feed-item vocabulary) | **Yes, a spec without code.** It is a law, not a class; the spec is the only place it exists. | component-canon §6 |
| **Folded component** (`FlowCalendarGrid`, `FlowMonthGrid` → `FlowCalendar`) | The folder **stays** with `Status: folded → see <target>`. A dangling spec is a fact about history, not drift. | its target's spec |

**Consequences, so the rule is checkable and not decorative:**

- A spec-without-code folder is **only** legitimate as a *vocabulary concept*, a *folded* marker, or a **historical fix record for a layout surface** (`components/FlowTopBar/` — the top-bar markup lives in `MainLayout`; the law is page-canon §1). Its `Status` line must say which. Anything else is drift — fix the folder or delete it.
- A component-without-spec is drift, **except** for the "No" rows above.
- **When the code and the § disagree, the spec records the divergence in its Discrepancies section and flags it — it never documents the code as if it were canon.** A canon that silently mirrors the implementation has stopped being a law and become a second, worse copy of the source.

### Discrepancy bullets — cite, and stamp when you do (#2470)

Two sweeps (#2449, #2460) hand-removed 69 stale Discrepancy claims in one session — expensive, and it fixed the symptom, not the mechanism that produced it. A Discrepancy bullet is a claim about **code at a point in time**; it rots the moment the code moves, and nothing tells anyone unless the bullet can be mechanically re-checked.

**Going forward, a NEW bullet that carries a `verified:` stamp MUST also carry a code citation** — a backtick-quoted `path/to/File.cs:123` (or `.razor`/`.css`) reference to the thing the claim is about:

```markdown
- **RESOLVED (#2477).** `.ev-cap` had no skeleton placeholder... (`src/Web/FlowOS.Web/Components/Shared/EventDetail.razor.css:150`, verified: 2026-07-12)
```

Enforced by `WebUiCanonCitationGuardTests` (`tests/Architecture/`) — a bullet with `verified:` but no citation fails CI. **Pre-existing bullets without a stamp are not retroactively required to have one** — retrofitting all ~330 existing Discrepancy bullets across `docs/ui/**` would be exactly the expensive manual sweep this rule exists to stop needing; the stamp is opt-in per bullet, and only a stamped bullet is asked to also be checkable.

**Why a stamp, not just a citation:** an unstamped citation still rots silently — nobody knows whether "as of when" the claim was true. `scripts/canon-check-staleness.ps1` scans every stamped+cited bullet, checks (via `git log`) whether the cited file has commits after the stamp, and reports (not fails — "the ground moved, re-check it" is not "the claim is false") any bullet whose citation is now stale. Run it instead of a manual sweep; that is the mechanism replacing #2449/#2460's hand work.

**Deliberately out of scope here** (#2470's own guard-rail): auto-generating canon from code — a canon that mirrors the code has stopped being a law (see above). Retracting a bullet automatically when a PR fixes its defect (closing the loop at the source) is a real future improvement but needs the pre-commit canon-check to be diff-aware of *which* Discrepancy a change resolves — not attempted in this pass.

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

## Drafts & archive — relocated to [`/_archive`](../../_archive/README.md)

Open briefs, speculative specs, and superseded/declined UI docs now live outside `docs/` at the repo root: [`_archive/ui-drafts/`](../../_archive/ui-drafts/README.md) and [`_archive/ui/`](../../_archive/ui/README.md). Not authoritative.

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
