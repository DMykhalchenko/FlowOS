# Verification walkthrough — scenarios + quality matrix in the browser (Prompt 2 of 2)

Trace ID: TRC-AI-PROMPT-VERIFY-001

## Purpose

Verify the IMPLEMENTED UI against the fixed docs by walking the role-based scenarios in the browser on
target devices, and grading every component × device cell against the quality matrix. Find where the
build diverges from the docs; bring it to the agreed finished look + behaviour. Эталон = the fixed docs
(TRC-*); you MAY propose improvements as you go, but the PASS bar is doc-conformance. Runs AFTER
Prompt 1 (TRC-AI-PROMPT-DEMOSEED-001) has seeded the scenarios. Paste into a Claude Code session.

You have browser access — drive the browser yourself across the target devices (do not just produce a
checklist). This run MAY make UI fixes for divergences, staged with stop points.

---

## Read first

**START HERE:** `docs/ai/prompts/session-onboarding-ui-shell.md` (TRC-AI-ONBOARD-UISHELL-001) — the
narrative thread + standing instructions (ЦУ): what's canonical vs stale among the mockups, why the
person-accent is a plain circle (interim), why the shell dock is 3 not the 4 that `_mockup-17` draws,
and the эталон=docs rule. Read it before the docs below.

```
docs/product/verification-scenarios-and-quality-matrix.md  TRC-VERIFY-SCENARIOS-001 ← scenarios + matrix
docs/product/shell-os-navigation-feed-path.md              TRC-SHELL-001
docs/product/feed-component-vocabulary.md                  TRC-FEED-VOCAB-001  ← composition law
docs/product/feed-projection-and-forward-navigation.md     TRC-FEED-PROJECTION-001
docs/product/avatar-ouroboros-ring.md                      TRC-AVATAR-OUROBOROS-001
docs/product/calendar-grid-of-feed-stacks.md               TRC-CALENDAR-001
docs/product/icon-adapter-solar-registry.md                TRC-ICON-ADAPTER-001
docs/product/information-architecture-and-navigation.md    TRC-IA-NAV-001
docs/product/customer-journey-map.md                       TRC-CJM-001
```
Mockups `docs/ui/_mockup-13…19.html` are the visual reference. Start the demo stand:
`./dev.ps1 demo-up` (seeded by Prompt 1), web on http://localhost:8081.

## The two instruments

**1. The scenario formula** (Actor → Намір → Realization → Consequences) — the structure of each walk.
Walk every scenario S1–S8 from TRC-VERIFY-SCENARIOS-001: enter as the Actor, pursue the Намір, follow
the Realization path screen by screen, confirm the Consequences are observable. Start at the LANDING
and go through to the last screen of each scenario.

**2. The quality matrix** (component × device) — the grading grid. For each component cell, check
look + behaviour + adaptivity against the doc that owns it. Devices: mobile · tablet · desktop · weak
Android · PWA offline. PASS = matches the doc.

## STOP POINTS

1. **Walk + grade (report only)** — walk all scenarios, fill the matrix, produce a divergence report
   (component × device × scenario → expected vs actual, severity). No fixes yet. STOP.
   While walking: maintain a **scenario correction log** — flag any scenario S1–S8 that turns out to
   be unreachable or whose spec does not match the current domain/UI; mark it `REVISED` and note what
   changed. The correction is part of Phase 1 output.
2. **Fix plan** — order divergences (by severity, by shared root cause), propose fixes. Include an
   **automation coverage table**: for every component × scenario graded, classify what can be
   closed by automated tests (`Component test` / `Integration test` / `E2E` / `Not automatable`) and
   where each test would live. Propose as issues (type/priority/milestone, Trace IDs); don't create yet.
   STOP for approval.
3. **Fix** — one divergence (or one coherent group) at a time, re-verify in the browser.

## PHASE 1 — Walk + grade (report only)

For each scenario S1–S8:
- enter as the Actor on the seeded data; follow the Realization path from the landing onward;
- at each screen, grade the components present against the matrix (look/behaviour/adaptivity per the
  owning doc) on each relevant device (resize / device emulation; verify weak-Android fade + PWA
  offline where applicable);
- confirm the Consequences (e.g. S2: booking appears in "Мої бронювання" and the event is focused in
  the feed; S5: trust-light only with three contributions, mastery +1 regardless).

Specific things to check (from the docs):
- **Composition law** (TRC-FEED-VOCAB-001): accent = tuning-fork (tallest, sets row height; sizes
  `calc()`-derived, not per-breakpoint absolutes); person accent = circle, type accent = squircle;
  left 2/3 + right 1/3 role-stripes (Context·Essence·Details, right reorderable); a stripe renders only
  if data present; detail = the SAME feed-item expanded, not a separate component.
- **Shell** (TRC-SHELL-001): dock = three (Стрічка · Календар · Профіль); top-bar shows the ACTIVE
  FEED (mobile + web); FADE under the dock (not blur); master ~400px fixed, detail elastic; layout law
  (narrow=sheet, wide=master-detail); Стрічка = the available-feeds window; Календар = its own button.
- **Avatar** (TRC-AVATAR-OUROBOROS-001): person accent — circle now (ouroboros geometry may still be
  pending; note if it is the plain circle vs the ring), discipline-light colour.
- **Icons** (TRC-ICON-ADAPTER-001): Solar via `FlowIcon`/`IIconRegistry`, inline (no CDN), render
  offline; type icons in squircle.
- **Adaptive volume + link** for dense surfaces (former FlowDataGrid): device-appropriate volume + a
  link to more (bottom on narrow, master/detail on wide).

Deliver the divergence report + the filled matrix, then STOP.

## PHASE 2 — Fix plan (no code yet)

Order divergences by severity and shared root cause (a single CSS/token fix may clear many cells).
Separate true doc-divergences (must fix) from proposed improvements (offer, don't auto-apply). Map to
issues (type/priority/milestone, Trace IDs) — propose, don't create here.

**Automation coverage table** (required output of Phase 2):
For every (component × scenario) pair graded in Phase 1, add one row:

| Component | Scenario | Behaviour | Automation type | Where |
|---|---|---|---|---|
| FlowFeedItem | S2 | accent = tuning-fork, sets row height | Component test | `tests/Unit/FlowOS.Tests.Unit.Web/` |
| … | … | … | Not automatable (visual) | — |

Types: `Component test` (Blazor bUnit), `Integration test` (WebApplicationFactory), `E2E` (Playwright),
`Not automatable` (subjective visual, device-specific). Propose as backlog issues but do not create here.

STOP for approval.

## PHASE 3 — Fix (staged)

- One divergence or coherent group at a time; re-verify in the browser on the affected devices.
- Respect hard rules: layout by CSS breakpoint, never C# `if(IsMobile)`; no cross-module refs;
  ITenantOwned; rule №6 (no changes beyond the divergence); new domain behaviour → unit test before PR.
- `./dev.ps1 fast` before commit; never `--no-verify`. Issues/PRs via `flowos-github`, never raw `gh`.

## Guardrails

- Эталон = the fixed docs. PASS = doc-conformance. Propose improvements as you go, but don't silently
  redesign — surface proposals separately for owner approval.
- Walk from the LANDING through to the last screen of each scenario — the landing is in scope (it was
  not updated to the new visual language; flag divergences there too).
- Drive the browser yourself on each target device; don't substitute a checklist for an actual walk.
- Finite sets (components × devices, scenarios S1–S8) → the grading terminates; don't polish beyond the
  matrix.
- Keep the two accent shapes distinct (person circle/ouroboros vs type squircle) on every device.
