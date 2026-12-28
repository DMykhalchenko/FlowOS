# Brand Mark — Current Truth

Trace ID: TRC-BRAND-WORDMARK-001
Related: design-concept.md (TRC-DESIGN-CONCEPT-001), design-philosophy.md (TRC-DESIGN-PHILOSOPHY-001),
  loading-and-progress-spec.md
Status: Logo concept SETTLED. Geometry = Claude Code render-loop task (sighted iteration).
Decision history: two superseding addenda (dragon/ensō concepts voided, then merged into this
  doc) lived at the repo-root `_archive/general/`, deleted with the rest of it in #4348;
  recoverable via git history. See `docs/trace-map.md` Archive Index for the one-line reason
  each carried.

---

## Logo — SETTLED

**The logo is the "flowOS" wordmark — canonical geometry in [`components/FlowWordmark/brand/wordmark-mono.svg`](components/FlowWordmark/brand/wordmark-mono.svg).**

- **"flowOS" as one mark.** The "flow" letterforms with "OS" as a lighter, smaller suffix — all in a single SVG (5 paths, viewBox `0 0 1024 672`).
- **Source of truth:** [`components/FlowWordmark/brand/wordmark-mono.svg`](components/FlowWordmark/brand/wordmark-mono.svg). The `FlowWordmark` Blazor component (`src/Web/FlowOS.Web/Components/Shared/FlowWordmark.razor`) inlines these paths directly — do not modify paths without updating the SVG file too.
- **Colour:** `--sumi` washi ink via `currentColor`, themed for light/dark with the app's `[data-theme]` toggle. Override via `--logo-color` CSS custom property.
- **Static** in header, sidebar, auth screens. MAY draw-on once at first load on the landing hero only. Respects `prefers-reduced-motion`.
- **No kanji.** No separate badge/emblem. No dragon, no S-curve creature, no figurative element. No circle mark, no green square seal. All voided.
- **One exception (DEC-452, D52-K24):** `FlowWaiterMascot` may turn the three-drop mark and give it a face. The wordmark, the header, the app icon and the loading screen stay static.
- **Usage:** `<FlowWordmark Size="FlowWordmarkSize.Header" />` (header/auth), `FlowWordmarkSize.Nav` (sidebar), `FlowWordmarkSize.Splash` (landing hero).

---

## Spinner / loading indicator — OPEN

The loading spinner is NOT decided. `loading-and-progress-spec.md` holds the ensō arc as one candidate, but no brand spinner has been approved. Leave open until decided. Do not assert a spinner choice.

---

## Product name in prose

The product name remains **FlowOS** in prose, headers, and documentation. The *logo* is "flow"; the product is still named FlowOS in running text.

---

## Brand coherence rules

- Logo, flow line, and mastery map are three distinct visual roles — never blend.
- Element/discipline colours (mastery map) never appear in the logo. Brand colour is `--take` only.
- The logo is quiet; product voice comes from the system, not from the mark.

---

## Geometry (Claude Code render-loop task)

Letterforms and the fluid `o` are where blind authoring fails. The logo is drawn sighted:

1. Draft the "flow" wordmark: monoline, flowing `o`, brush width-modulation, `--take`, both themes.
2. Render at hero / header / sidebar (~24px) sizes; small-size variant if needed.
3. Show options; nothing else (no badge, no spinner, no kanji) in this slice.
