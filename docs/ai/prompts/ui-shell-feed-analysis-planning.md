# UI Shell & Feed — Analysis + Planning Prompt

Trace ID: TRC-AI-PROMPT-UISHELL-001

## Purpose

Restore the full UI design vector for the FlowOS shell + feed surface and produce an
**analysis (discovery) + plan (phases/stories)** — **no implementation code in this run**.
Paste into a new Claude Code session. This run STOPS at an approved plan; implementation is a
separate later run.

This is the consolidated output of a long design session. All decisions are in `docs/product/*.md`
(native markdown). Do not re-derive them — read them, reconcile against the real code, and plan.

---

## What this UI package is (one sentence)

An OS-like three-layer shell (top-bar · content · floating nav-dock of **three** buttons —
**Стрічка · Календар · Профіль**) whose home, Стрічка, is the **unified window of the user's available
feeds** (structured by projection; HATEOAS as a *metaphor*, not a protocol), presented as a
**feed-path** (focus on the role's next step = "наступний крок") with a **focused-event detail** on
wide screens; **Календар is a separate button** (the month/grid projection); persons render as an
**ouroboros discipline-light ring**, feed-types as **squircle thin-contour icons**.

---

## Read these first (authoritative, by Trace ID)

```
docs/product/shell-os-navigation-feed-path.md          TRC-SHELL-001        ← canonical shell (READ THE REVISION NOTE)
docs/product/feed-component-vocabulary.md              TRC-FEED-VOCAB-001   ← feed / feed-item / stack
docs/product/feed-projection-and-forward-navigation.md TRC-FEED-PROJECTION-001 ← feed-item = projection
docs/product/avatar-ouroboros-ring.md                  TRC-AVATAR-OUROBOROS-001
docs/product/calendar-grid-of-feed-stacks.md           TRC-CALENDAR-001     ← month/grid projection
docs/product/icon-adapter-solar-registry.md            TRC-ICON-ADAPTER-001 ← Solar via embedded JSON adapter
docs/product/information-architecture-and-navigation.md TRC-IA-NAV-001      ← 12 IA decisions
docs/product/trust-mutability-three-contributions.md   TRC-TRUST-3CONTRIB-001 ← context only, not UI
```

Mockups (static HTML, reference for look/behaviour — not production code; note some predate the
3-button dock revision — TRC-SHELL-001 text wins on the dock composition):
```
docs/ui/_mockup-13-generic-feed-card.html    feed-item card + stack (iOS model)
docs/ui/_mockup-14-avatar-ouroboros.html     ouroboros avatar (tapered, growth, degradation)
docs/ui/_mockup-15-calendar.html             calendar month projection: date → mini-menu → launch
docs/ui/_mockup-16-dock-edge.html            fade-under-dock study (FADE chosen over BLUR)
docs/ui/_mockup-17-shell-final.html          top-bar + content + nav-dock (shows 4; dock is now 3)
docs/ui/_mockup-18-feed-path-detail.html     feed-path (focus on nearest) + focused-event detail
docs/ui/_mockup-19-card-grid-accent.html     feed-item composition law (accent tuning-fork + role-stripes)
```

Also read the existing UI conventions and the real components named below.

---

## STOP POINTS (do not skip; this is the staged pattern)

1. **Discovery only** — read code, produce a findings report. STOP, wait for owner.
2. **Plan** — phases + stories with explicit ordering and stop points. STOP, wait for owner approval.
3. (Later run) implementation, one phase at a time.

Do **not** write or modify code in this run. Heavy/complex sub-topics → push into **appendices** and
reference them from the main plan (keep the main line readable).

---

## PHASE 1 — Discovery (report only, no changes)

Investigate the real codebase and report what exists vs. what the docs require. Be concrete (file
paths, type names). Cover:

1. **Feed surface today.** `src/Web/FlowOS.Web/Components/Shared/FlowFeed.razor` (+.css) and
   `IFeedItem.cs`. Confirm: the `@typeparam TItem where TItem:IFeedItem` shape; the Week/Month toggle
   (WindowSpan 7/30); day-grouping; states (skeleton/empty/error); GoBack/GoForward (time window).
   Report how far this matches the feed-path (Стрічка) and where it differs. Note: Календар is now a
   SEPARATE destination, so the Month view may move out of this toggle into its own surface.
2. **IFeedItem contract.** Is it event-shaped (StartUtc/EndUtc/Capacity/…)? TRC-FEED-PROJECTION-001
   wants a SPLIT: a base feed-item (Id · Title · feed-time · accent · status · primary-action ·
   source-ref) vs. an event-flavoured one. Report what a split would touch.
3. **Available-feeds projection (Стрічка core).** TRC-SHELL-001 says Стрічка = the unified window of
   the user's AVAILABLE feeds, structured by projection, availability computed server-side by rules
   (by facet + by state). Report what exists for this today (any per-user feed registry? any notion of
   "available feed types per role/state"?) and what a read-model for it would need. This is a metaphor
   (HATEOAS-like), NOT a literal hypermedia transport — do not build link-bearing payloads.
4. **List surfaces / tables.** Where is `FlowDataGrid` used (CRM, Payments, Schedule, Memberships,
   Notifications)? Inventory call sites. Plan: adaptive-volume + link (show what the device allows,
   rest behind a link — bottom on narrow, master/detail on wide), NOT a blanket "tables→cards".
5. **Shell / navigation today.** `RoleNavigationShell.razor` (+.css), `FacetSwitcher.razor`,
   `IActiveFacetStore.cs`, `MainLayout.razor`. Compare against the three-layer model (top-bar +
   content + bottom nav-dock of THREE: Стрічка · Календар · Профіль). Note the duplicate
   `.flow-nav-island` (TRC-IA-NAV-001 #1). Note that notifications/settings/facet belong in the TOP BAR.
6. **Avatar today.** Find every avatar render (the gradient-cube `linear-gradient(135deg,…)+box-shadow`).
   List sites to replace with the ouroboros ring component.
7. **Calendar / month today.** How the Month view renders now vs. the grid-with-type-spines +
   date→mini-menu the calendar doc wants. Report the per-day type-presence data needed (date → set of
   feed-types) and whether any read-model exists.
8. **Discipline / element colours.** Where discipline → colour mapping lives (earth/fire/metal/water/
   wood). Needed by avatar gradient, card accent, type colours.
9. **Icons today.** How icons are rendered now (inline SVG in markup? a component? a pack?). The target
   is a thin adapter (TRC-ICON-ADAPTER-001): `FlowIcon` + `IIconRegistry` over an EMBEDDED JSON registry,
   icon set = Solar (MIT, bold-duotone), semantic names at call sites. Reference payload ready at
   `docs/ui/icon-registry.solar.reference.json`. Report what exists and what the adapter would replace.
10. **Top-bar / active-feed indicator.** Where the top-bar context ("My Studio") is rendered. Target:
    it must also show the ACTIVE FEED (Стрічка / launched feed / Календар), mobile + web. Report the
    component + how active-feed state would reach it.
11. **Hard-rule check surface.** Confirm the module boundaries the plan must respect (no cross-module
   refs; ITenantOwned; Web is composition root). Note any place the UI work risks crossing them.

Deliver Phase 1 as a findings report (markdown), then STOP.

## PHASE 2 — Plan (phases + stories, no code)

From the findings, produce a phased plan. Constraints:
- Order from foundation upward. Suggested spine (challenge it if discovery disagrees):
  (a) discipline-colour registry + ouroboros avatar component (leaf, low-risk, high reuse);
      and the icon adapter (TRC-ICON-ADAPTER-001): `FlowIcon` + `IIconRegistry` + embedded Solar JSON
      (also a leaf, unblocks every icon below);
  (b) feed-item card built on the COMPOSITION LAW (TRC-FEED-VOCAB-001): accent = tuning-fork (single
      absolute `--accent`, everything else `calc()`-derived; person = circle, type = squircle); left
      2/3 + right 1/3 role-stripes (Context·Essence·Details, right reorderable); roles semantic so
      event/CRM/payment share one frame; detail = the SAME item in an expanded layout (not a separate
      component); accent gradient −20% accent fill;
  (c) base feed-item vs event-flavoured split (TRC-FEED-PROJECTION-001) + one projection as proof;
  (d) shell three-layer (top-bar + content + nav-dock-3 + fade) + layout law (narrow=sheet,
      wide=master-detail) with the feed-path + focused-event detail + the top-bar ACTIVE-FEED indicator;
  (e) Стрічка as the unified window of available feeds: available-feeds projection rules (by facet +
      state) + the stack component (iOS model) + notifications;
  (f) Календар as its own button (month/grid projection: grid + type-spines + date→mini-menu→launch);
  (g) migrate dense surfaces (FlowDataGrid call sites) to the adaptive-volume + link pattern, one
      module at a time.
- Each phase: goal, touched files/areas, the invariant(s) it must preserve, a clear DoD, and a stop
  point. Keep phases independently approvable. Push heavy detail into appendices.
- Respect the hard rules: no cross-module references; every aggregate/entity ITenantOwned; no business
  logic in infra/app that belongs in domain; no features/abstractions beyond the task (rule №6);
  domain behaviour needs a unit test before PR; layout by CSS breakpoint, never a C# `if(IsMobile)`.
- Flag anything that needs a product decision before it can be built. Known open items:
  - "available feeds" rules: which feed is available in which facet/state (the projection rules);
  - whether Пошук returns later as pinned "shortcuts" to feed projections (deferred);
  - ouroboros avatar geometry (gap-per-glyph, centring) — the accent slot uses a plain circle until then.
- Map each phase to issues following the repo process (type/priority/milestone labels, parent
  relation, Trace IDs). Do NOT create issues in this run — just propose them. Task creation later goes
  through `flowos issue start` / `flowos issue finish`, never raw `gh pr create`.

Deliver Phase 2 as a plan (markdown), then STOP for approval.

---

## Guardrails

- No code changes in this run. Discovery + plan only. Heavy sub-topics → appendices.
- Believe the real code over the docs where they conflict; report the conflict.
- Keep the two icon shapes distinct: person = ouroboros ring; feed-type = squircle thin-contour.
- Icons = **Solar** (MIT) via the thin adapter (TRC-ICON-ADAPTER-001): `FlowIcon` + `IIconRegistry`,
  EMBEDDED JSON registry (not wwwroot, not appsettings), semantic names at call sites, inline SVG with
  `currentColor`. No runtime CDN fetch. No hybrid icon sets. Person avatar (ouroboros) stays separate.
- Top-bar shows the ACTIVE FEED (mobile + web) as a compact window-title indicator.
- FADE under the dock (not blur). **Dock = THREE: Стрічка · Календар · Профіль** (Пошук removed for
  now). System items (Сповіщення, settings, facet) live in the TOP BAR.
- **Стрічка = unified window of AVAILABLE feeds**, structured by projection (HATEOAS as a metaphor;
  availability computed server-side by facet+state rules; stacks + feed-path live here; per-facet
  projections — one person, several roles, each role shows its own projections; flow = if we know the
  next action, we assist via the flow-feed).
- **Календар = its own button** = the month/grid projection (two projections of the same events, two
  destinations).
- Master column fixed (~400px); detail elastic. Do not widen feed-items on large screens.
- Feed-item COMPOSITION LAW (TRC-FEED-VOCAB-001, mockup 19): accent = tuning-fork (one absolute
  `--accent`, the rest `calc()`-derived — NOT per-breakpoint absolute sizes); person accent = circle
  (later ouroboros, same shape), type accent = squircle; left 2/3 + right 1/3 role-stripes
  (Context·Essence·Details), right reorderable; roles semantic (one frame for event/CRM/payment, a
  stripe renders only if data present); detail = same item expanded, not a separate component.
- Dense surfaces: adaptive volume + a link to more (bottom on narrow, master/detail on wide).
