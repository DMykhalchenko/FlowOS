<!-- STATUS: ARCHIVED — orientation handoff from 2026-05 design session. References old 忍 logo (voided), old persona model (superseded by personas-human-first.md). Not a current-truth document. -->

# Claude Code Handoff — Washi / Practitioner-First Design Session

Trace ID: TRC-CC-HANDOFF-001
Purpose: orient a Claude Code session to what was decided in the design/chat
sessions and what to do next. This is a map + task note, not a spec itself —
each item points to the authoritative doc.

---

## What happened (context in one paragraph)

FlowOS pivoted to **practitioner-first** (the teacher owns a portable brand,
clients, and reputation; the studio is a venue they choose). In parallel the UI
visual language was redesigned to **Washi** (Japanese woodblock / ink-wash on
paper: warm earthy palette, bamboo-green primary, sumi ink, paper surfaces,
Zen typefaces, paper-grain texture, light + dark). A mastery concept was added:
mastery shown as a **colour map of competence across disciplines**, not a linear
rank. All of this is in docs now; little/no implementation code has changed yet.

The system is **static by default** — no animation on persistent elements. The
ONE sanctioned place for motion is transient load/entrance (see loading spec).

---

## Authoritative docs (read in this order)

Foundations / why:
- `docs/product/design-philosophy.md` — the "why" (7 principles). Tie-breaker.
- `docs/product/vision.md` — teacher-first positioning.
- `docs/product/product-constitution.md` — never-do commitments.

Visual system:
- `docs/product/design-concept.md` — washi palette (light/dark), type, texture.
- `docs/product/design-concept-addendum-palette-logo.md` — discipline (element)
  palette, FINAL logo (static 忍 seal), motion stance.
- `docs/ui/ui-system-spec.md` — applied foundations, icons, components, the 4
  page archetypes, responsive rules. **This is the build system for UI tasks.**
- `docs/ui/design-system.md` — terminology, message standards, localization,
  Radzen boundaries, accessibility. (Palette/type sections SUPERSEDED by washi —
  marked inline.)

Trust / mastery:
- `docs/product/trust-economy.md` — Довіра, acts, Щаблі, Порука, 7 invariants.
  DO NOT violate the 7 constitutional invariants.
- `docs/product/mastery-map.md` — competence-map concept (addendum, doesn't
  override trust-economy). Has OPEN items — do not hard-code relational
  mentorship mechanics yet.

Domain:
- `docs/architecture/domain/practitioner-first-blueprint.md` — Practitioner context.
- `docs/architecture/domain/practitioner-infrastructure-spec.md` — PlatformDbContext etc.
- `docs/architecture/domain/scheduling-booking-blueprint.md` — scheduling/booking entities.
- `docs/architecture/domain/invariants.md` — INV-* codes.

Page-level:
- `docs/ui/_archive/ui-page-map-and-plan.md` — every page → archetype, gaps, the 6 epics.
- `docs/ui/blueprints/booking-flow-waitlist-availability.md` — booking UX (routes updated to `/me/*`, `/book/{id}`).
- `docs/ui/blueprints/calendar-hoteling-spec.md` — calendar (day/week/month) + hoteling SpaceTile.
- `docs/ui/contracts/information-architecture.md` — UI shells → archetypes, guards.
- `docs/ui/contracts/loading-and-progress-spec.md` — loading screen + spinners (NEW, do this early).
- `docs/ui/practitioner-public-page-spec.md`, `docs/ui/landing-page-blueprint.md`.

Personas:
- `docs/product/personas-and-workflow-journeys.md` — rewritten teacher-first (Variant A).

Reference mockups (visual intent, not code to copy):
- `docs/ui/brand-assets/*.html` — washi mockups (mobile, profile, admin, logo seal,
  mastery aura). NOTE: these may still be sitting in the chat outputs and not yet
  committed — if missing from brand-assets/, ask the user for them.

---

## Settled decisions (do not re-litigate)

- **Logo**: static 忍 seal (bamboo-green square, carved edge, Mincho glyph). No
  animation. Coin/stone/stream/animated-glint were explored and rejected — see
  design-concept-addendum.
- **System is static**; motion only for transient load/entrance, respects
  `prefers-reduced-motion`.
- **Mastery** = colour map by discipline (element clusters, internal logic, NEVER
  surface element names/glyphs in UI — only discipline names + colours).
- **Довіра** = irreducible base unit, unchanged.
- **Personas Variant A**: Practitioner absorbs Instructor; no separate staff-only
  instructor persona.
- **Routes**: student client area is `/me/*`; booking is `/book/{sessionId}`;
  practitioner has `/practitioner/schedule`, `/practitioner/spaces`,
  `/practitioner/trust`, `/practitioner/collaborations`; discovery is `/classes`.

---

## OPEN items (do NOT implement; flag if you hit them)

- Discipline → element cluster mapping table (mastery-map.md OPEN #1).
- Учень/Наставник relational roles + "an Учень cannot have an Учень" invariant
  (mastery-map.md OPEN #2–4). Treat per-discipline Щаблі as the working model.
- Saturation/glow formulas; whether `TrustLedgerEntry` needs a discipline tag
  (likely yes) — mastery-map.md OPEN #5–6, practitioner-infrastructure-spec OPEN.
- product-IA `docs/product/information-architecture.md` still uses `/app/*`;
  reconcile to `/me/*`.
- 4 new calendar/hoteling routes need adding to page-map + IA.

---

## Suggested work order (from ui-page-map-and-plan.md epics)

1. **Epic 1 — UI Foundation** (M0, P0, blocks everything): washi token sets
   (light/dark under `[data-theme]`), grain utility, icon set, static 忍 seal
   component, core Flow* primitives revalued to washi, layout shells, theme switch.
2. **Loading & spinners** (small, do alongside Epic 1): see loading-and-progress-spec.md.
3. **Epic 2 — System & Auth pages** (M0, P0): sign-in/out, register, password,
   verify, 404/403/500. Nothing ships without these.
4. **Epic 3 — Tenant student surfaces** (M1, mobile-first): `/p/{slug}`,
   `/classes`, `/book/{id}`, `/me/*`.
5. **Epic 5 — Practitioner workspace** (M1, parallel): profile, schedule, spaces,
   trust (own raw ledger — distinct from public aggregate), collaborations.
6. **Epic 4 — Admin repaint** (M1–M3, by module).
7. **Epic 6 — Landing** (M3).

---

## Process reminders (from repo conventions)

- Branch via `flowos-github work start --issue <N>`; PR via `work finish`. Never
  `gh pr create` directly. Never `--no-verify`.
- `./dev.ps1 fast` before commit; `./dev.ps1 ci` for full.
- Hard rules still apply: no cross-module refs, ITenantOwned everywhere (except
  IPlatformOwned for Practitioner/Trust), domain errors via InvalidOperationException
  with dot-keys, unit test before PR, no commented-out code.
- Every doc touched by a change must be updated in the same change (DoD).

---

## Logo build — completed (issue #646)

The gyosho 忍 vector mark is built and committed:

| Output | Path |
|--------|------|
| Full mark SVG (512 × 512 viewBox) | `forge/brand/nin-gyosho.svg` |
| Favicon / compact SVG (64 × 64 viewBox) | `forge/brand/nin-gyosho-16.svg` |
| Blazor component — full mark | `src/Web/FlowOS.Web/Components/Brand/NinGyoshoLogo.razor` |
| Blazor component — favicon | `src/Web/FlowOS.Web/Components/Brand/NinGyoshoFavicon.razor` |
| Source font (OFL 1.1) | `forge/brand/YujiSyuku-Regular.ttf` |
| Direction prototype | `docs/ui/brand-assets/washi-logo-gyosho-directions.html` |

Usage in Blazor: `<NinGyoshoLogo Size="64" Class="flow-logo-take" />` where the
caller sets `color: var(--take)` or `color: var(--ouchre)` via CSS. Both
components use `currentColor` — no hard-coded colour in the SVG. The glyph is
ready for a calligrapher to refine (clean single-path vector).

The old `FlowOSSeal` component (square backing plate) remains for backward
compatibility with nav and loading screen. Migration to the free-standing mark
can proceed incrementally.

---

## First concrete task suggestion

Open Epic 1 as the entry point. If you want a single self-contained starter that
produces visible result fast: implement the washi token CSS (both themes) + a
theme switch, then wire the new `NinGyoshoLogo` into the loading screen + spinner
from loading-and-progress-spec.md. That gives a visible, on-brand shell to build
the rest on, and validates the token system end to end.
