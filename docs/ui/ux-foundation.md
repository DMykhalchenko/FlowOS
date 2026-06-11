# UX Foundation — Method, References & Test Contract

Trace ID: TRC-UX-FOUNDATION-001
Status: Foundation — VERIFIED 2026-06-11. The method is SETTLED. All [verify]
markers resolved via live source fetch; audit trail in references/ux-foundation-sources.md.
Key outcomes: Hoober zone % → no hard figures in primary source (qualitative zones);
MIT TouchLab mm → 1.6–2cm fingertip confirmed; M3 48dp → M3 pages 404, M2 basis.
Related and composed-with (does not replace these — sits above them as the method):
- design-concept.md (TRC-DESIGN-CONCEPT-001) — washi tokens (palette/type/space): VALUES
- design-philosophy.md — the *why* (stillness, depth-via-material, restraint)
- ui-system-spec.md (TRC-UI-SYSTEM-001) — applied blocks, foundations
- component-catalog.md (TRC-UI-BLUEPRINT-001) — the Flow* component families (names)
- icon-system-spec.md (TRC-ICON-SYSTEM-001) — icon optical tiers
- design-system.md — Radzen-is-baseline-for-admin decision, token names
- frontend-testing-spec.md (TRC-FE-TESTING-001) — how the tests below run
- frontend-ux skill (.claude/skills/frontend-ux) — per-task discipline
- flow-line-system-spec.md (TRC-FLOWLINE-001) + addendum-001 — the connective layer
- mobile-ios.md — ergonomics reference, already in the skill

---

## 0. Purpose & the core idea

This document is the **method** for building FlowOS UI — the "Evans for the
frontend" the project asked for: a foundational language + a test contract, built
**bottom-up** like backend work, so layout is *derived and verified*, not guessed.

The problem it solves: the build reads as "Bootstrap, but drifted" because the UI
was assembled **top-down (screens first)** with no agreed component vocabulary, so
controls and placement vary page to page. The fix is to build **bottom-up
(components first)**, where every level is specified, measured, and tested before
the next is built — so a chaotic screen becomes impossible by construction.

Three things combine:
1. **A reference foundation** (three researched bodies of work — not invented rules).
2. **Atomic build order** (Frost) — atom → molecule → organism → template → page.
3. **A backend-style test contract** — every level has metrics + assertions; a
   level is not "done" until green on the device matrix. Design is run into tests.

---

## 1. Reference foundation (the ground truth — measured, not guessed)

Like Evans/DDD for the backend, the frontend method rests on canonical, researched
sources rather than taste. Three layers, each measured:

| Layer | Canonical reference | What it provides |
|---|---|---|
| **Component structure** | **Atomic Design — Brad Frost** (atomicdesign.bradfrost.com) | the vocabulary: atom → molecule → organism → template → page. Note: Frost states "atomic design is not a linear process" — the level names are his; the sequential build-gate (approve before ascending) is FlowOS engineering discipline, not a Frost claim. |
| **Input ergonomics** | **Steven Hoober** (thumb-zone field research, *Designing Mobile Interfaces*) · **Apple HIG** (44pt) · **Material 3** (48dp) · **Fitts's Law** (pointer) | reachable zones + minimum target sizes, differentiated by input type |
| **Anthropometry** | population **percentile hand/finger tables** (5th–95th), already encoded in HIG/Material target sizes | target sizes sized for a *population*, not an individual |

Honest boundaries of the ergonomic layer (so the method stays honest, not pseudo-precise):
- We design for **population percentiles (5–95)**, never an individual's hand. Goal
  = "reachable/operable for ~90% of grips", not millimetre optimisation for one user.
- **Differentiate by input type.** Touch surfaces (phone/tablet): thumb-zone +
  finger-pad size. Pointer surfaces (laptop/mouse): Fitts's Law (time ∝
  distance/size), not grip. One contract, two models.
- **Precision has a ceiling.** Hitting researched zones and sizes is the goal;
  past that, grip variance exceeds the effect — stop. HIG's 44 already *is* the
  anthropometry computed; don't re-derive it.

Values that are stable and confirmed (sources in references/ux-foundation-sources.md):
touch target ≥44px (HIG / WCAG 2.1 — 44 CSS px) / ≥48dp (Material Design M2
baseline; M3 pages were inaccessible at verification 2026-06-11 — same standard);
8px spacing grid (4px half-step); body ≥16px on mobile (also prevents iOS focus
auto-zoom); Fitts's Law as the pointer model (Fitts 1954, MT = a + b·log₂(2D/W)).
Anthropometric basis: MIT TouchLab fingertip 1.6–2cm, NNG minimum 1cm×1cm; the
44pt/48dp standards encode this range (no single derivation paper — consensus).
Values that were [verify] are now resolved; see references/ux-foundation-sources.md.

---

## 2. Device matrix (the input contract — fixed boundaries)

The fixed set of supported viewports. These are the *boundary values* every metric
and test is evaluated against (like edge cases in a test suite).

| Class | Reference device | Logical width | Input | Role |
|---|---|---|---|---|
| Small phone | iPhone SE / mini | 375px | touch | hardest case, lower bound |
| Base phone | iPhone 14/15 | 390px | touch | audience median (students) |
| Large phone | 15 Pro Max / Android | 430px | touch | |
| Tablet portrait | iPad 10.9" | 820px | touch | practitioner |
| Tablet/laptop | — | 1024px | touch+pointer | sidebar-layout threshold |
| Desktop | — | 1440px | pointer | admin |

Rules:
- **Mobile-first**: the 375/390 layout is designed first and adapted up, never
  derived down. (Students are the largest audience, on phones.)
- **Breakpoint of record**: phone (one-column + bottom-reachable primary) below
  ~768px; sidebar + content at/above the tablet/laptop threshold.
- Touch targets ≥44px hold on *all* touch classes including iPad.

---

## 3. Two contracts (this is the key structural insight)

The system has **two distinct contracts**, mirroring backend "aggregate contract"
vs "integration contract". Keeping them separate is what stops both Bootstrap-drift
AND the "World of Goo" failure mode.

### 3.1 Component contract (atomic — what a component IS)
Each component, at each atomic level, declares:
- **Metrics** — size/padding/spacing derived from tokens + device matrix.
- **States** — the State Contract from component-catalog (loading, empty, disabled,
  readonly, validation error, permission denied, destructive confirm, success/fail)
  — only those it can naturally show.
- **Anchors** — *publish-only* points where a flow line MAY enter/exit, tucked under
  an edge (see 3.2). Declaring anchors never makes the component depend on a line.

### 3.2 Connection contract (flow-line — how components RELATE)
The flow line is a **second layer above the component layer** — the formalised
"interaction between components" the project asked to test before full assembly.
It is governed by flow-line-system-spec.md + addendum-001, whose hard invariant is:

> **The flow line is never load-bearing.** Layout is independent of it; anchors are
> publish-only; the line is a consumer never a director; it silently doesn't draw
> where it can't lay; removing the whole overlay leaves composition identical.

So flow-line is the connection contract, but a **non-structural** one. Components
relate *visually* through it without *depending* on it. This is the World-of-Goo
guard: connections that decorate, never connections that hold.

---

## 4. Atomic build order (bottom-up, with approval gates)

Build and approve each level before the next. A level is "approved" only when its
metrics + states + (where relevant) anchors are specified AND its tests are green
on the device matrix. This is the gate that makes drift impossible.

| Level | Examples (from component-catalog) | Adds |
|---|---|---|
| **0 Tokens-in-effect** | washi Variables: paper/sumi/take/wave, --sp-*, --r-*, type | the raw values, as the single source (light/dark modes) |
| **1 Atoms** | FlowButton, FlowInput, FlowSelect, FlowIconButton, icon glyphs | one control; metrics + all states; anchors if any |
| **2 Molecules** | FlowField (label+input+error), FlowSearchBox, FlowButton+icon, FlowFieldError | composition rules: grouping, label↔control proximity |
| **3 Organisms** | FlowFilterBar, FlowForm, FlowTableToolbar, FlowDataGrid, FlowEmptyState | placement logic: where primary lives, hierarchy |
| **4 Templates** | list/index page, detail page, settings page, wizard | archetype layout: list > filter hierarchy; primary position |
| **5 Pages** | CRM, Payments, Bookings, Shop, Settings… | a template filled with real module data; no new patterns |
| **(over)** | flow-line overlay | reads anchors, draws connections; non-load-bearing |

Key consequence for the reported pain ("no logic in placement of fields/labels/
buttons"): **placement is an organism-level concern, not an atom-level one.** A
Radzen button inside FlowFilterBar sits where the FilterBar puts it. You don't need
a custom button to fix placement — you need a specified, tested FilterBar. Fixing
placement = specifying levels 3–4, not redrawing level 1.

---

## 5. Radzen mapping (the implementation path)

Decision of record (design-system.md): **Radzen is the baseline for admin/client;
custom only for public/landing.** The build's "ghost controls" are not "Radzen is
bad" — they are *un-themed Radzen* (defaults on pale paper, no washi theme). The
catalog-contract below is the missing theme + metrics + tests.

Strategy (recommended): **all admin atoms on Radzen under a washi theme.** Simple
atoms (button/textbox/select) are fully controllable via Radzen CSS parts + a Flow
wrapper; complex components (datagrid, datepicker, scheduler) accept Radzen's
internal structure and theme only the surface. Placement is owned by *your*
composition wrappers (molecules/organisms), so Radzen never dictates layout.
(Moving simple atoms off Radzen to fully-custom would need an ADR — not required;
the theme + wrappers solve the placement pain without it.)

The catalog-contract is a table, filled **bottom-up**, one row per component:

| Flow component | Radzen base | Themed parts (→ washi token) | Metrics (per device class) | States | Anchors | Test |
|---|---|---|---|---|---|---|
| FlowButton | RadzenButton | bg→--take, text→--on-take, radius→--r-md, border | h: 40 (md)/48 (primary-mobile); pad --sp-3/--sp-5; tap ≥44 | default/hover/focus-visible/active/disabled/loading | optional | bUnit states + Playwright size/tap |
| FlowInput | RadzenTextBox | bg→--paper-2, border→--line, focus→--take ring | h 40 (44 touch); ≤640 form width; pad --sp-3 | default/hover/focus/error/disabled/readonly | optional | render+axe+size |
| FlowField | (composition) | — | label→control gap --sp-2 < field gap --sp-5 (grouping provable) | error/required | — | proximity assertion |
| FlowFilterBar | (composition) | — | field + its action aligned; **primary NOT here** | — | enter/exit (line may pass) | placement assertion |
| FlowDataGrid | RadzenDataGrid | header row, hairlines, row hover, empty state | single header row; cell pad --sp-3 | loading/empty/error | — | visual + empty-state |
| … | … | … | … | … | … | … |

(The full table is filled as each component is built; this shows the shape. One
reference row done end-to-end — FlowButton — is the template for the rest.)

---

## 6. The test contract (design run into tests — the backend move)

Every level's requirements become **assertions**. A design is "accepted" when green
across the device matrix — the UI Definition of Done, parallel to the issue DoD.
Tooling is frontend-testing-spec.md (bUnit per-commit; Playwright + axe + visual on
PR/main; matrix on main).

Assertion families:
- **Atom**: size/padding match tokens; every declared state renders; AA contrast
  both themes; tap-target ≥44 on touch classes.
- **Molecule**: grouping provable (label↔control gap < inter-field gap); composition
  metrics hold; no full-width control on desktop; form ≤640px.
- **Organism**: placement law holds (primary action in the right place; filter is
  not the page hero; list precedes filter in hierarchy); reflow correct per class.
- **Ergonomic**: primary action within Hoober's natural-reach zone on phone classes
  (lower portion of screen — qualitative diagram, no hard percentage in primary
  source; practical proxy: bottom-third of screen, reachable without grip shift for
  ~49% one-handed users per Hoober 2013); pointer-frequent actions respect Fitts
  (closer/larger — MT = a + b·log₂(2D/W)) on desktop; tap target ≥44px (encodes
  fingertip 1.6–2cm / NNG 1cm×1cm minimum — MIT TouchLab via NNG/WCAG 2.1).
- **Connection (flow-line)**: hidden ends; never crosses text illegibly; survives
  reflow; and the **non-load-bearing test** (render with/without overlay →
  identical component metrics across the matrix). See addendum-001.

A checklist item that can be automated must not rely on agent diligence — the
frontend-ux skill defines the discipline, this contract enforces it.

---

## 7. Honest boundaries of this document

- **The method, atomic order, two contracts, Radzen strategy, and test approach are
  SETTLED.** They don't need a render to be correct.
- **Geometry is not done here.** Curves, exact placement, visual balance are drawn
  and verified by Claude Code's render loop (rsvg/Playwright → inspect → correct),
  not authored blind. This document gives the *contract*; the render loop produces
  the *picture* and proves it against the contract.
- **[verify] values** were resolved on 2026-06-11 via live fetch; see
  references/ux-foundation-sources.md for the full audit trail. Key outcomes:
  Hoober zone percentages → no hard figures in primary source, replaced with
  qualitative description; MIT TouchLab mm → 1.6–2cm fingertip confirmed via
  NNG/WCAG; Material 3 48dp → source pages 404, M2 basis noted, value unchanged.
- Numbers in §5's table are illustrative of the *shape*; the authoritative per-class
  numbers are computed when each component is built and tested.

## 8. First slice (how to start, bottom-up)
1. **Level 0**: lock washi tokens as the single source (already in design-concept;
   express as Variables/CSS custom props with light/dark).
2. **Level 1 reference atom**: build FlowButton end-to-end — Radzen base + washi
   theme + per-class metrics + all states + tests. This is the *template row* that
   proves the catalog-contract format.
3. **Level 2–3 where the pain is**: FlowField, then FlowFilterBar — these fix the
   "placement logic" complaint at the level it actually lives.
4. Verify each on the device matrix before moving up. Only then assemble templates
   and fill pages.
5. Flow-line overlay comes after templates exist, as the non-load-bearing layer.

## References
- Atomic Design: https://atomicdesign.bradfrost.com/chapter-2/ — five-level vocabulary
  (Frost explicitly: "not a linear process"; FlowOS build-gate is project practice)
- Apple HIG touch targets: https://developer.apple.com/design/human-interface-guidelines/accessibility — 44pt minimum
- WCAG 2.1 SC 2.5.5 — Target Size: https://www.w3.org/WAI/WCAG21/Understanding/target-size.html — 44 CSS px; cites MIT TouchLab
- Material Design (M2) accessibility: https://m2.material.io/design/usability/accessibility.html — 48dp
  (M3 pages inaccessible 2026-06-11; see references/ux-foundation-sources.md §3)
- Fitts's Law: Fitts, P. M. (1954). JESP 47(6):381–391. DOI:10.1037/h0055392
  Shannon/MacKenzie form (ISO 9241): ID = log₂(D/W + 1)
- Steven Hoober — thumb-zone: https://www.uxmatters.com/mt/archives/2013/02/how-do-users-really-hold-mobile-devices.php
  (colour-coded reach zones — qualitative; no hard % figures; ~49% one-handed, ~75% thumb)
- MIT TouchLab fingertip dimensions: cited in NNG https://www.nngroup.com/articles/touch-target-size/
  and WCAG 2.1 (fingertip 1.6–2cm; NNG minimum 1cm×1cm)
- Full source audit: docs/ui/references/ux-foundation-sources.md
- Radzen Blazor components: https://blazor.radzen.com
- All composed-with FlowOS docs listed in the header
