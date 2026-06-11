# Flow Line System — Spec & Build Methodology

Trace ID: TRC-FLOWLINE-001
Related: design-philosophy.md (stillness + transient-motion exception),
design-concept.md (washi tokens, --wave/--take), loading-and-progress-spec.md
(ensō arc — same line vocabulary), ui-system-spec.md, landing-modernization-fix-brief.md
Reference mockups (idea only, geometry NOT final):
  brand-assets/washi-landing-wave-hero.html,
  brand-assets/washi-flowline-weave-tier2.html,
  brand-assets/washi-flowline-hidden-ends.html
Status: Methodology SETTLED · geometry/params are a Claude Code render-loop task.

---

## Why this is a spec, not a finished design

The flow line is geometry — Bezier curves, segment joins, ducking under blocks.
That cannot be authored blind (no render). Chat prototypes captured the IDEA and
the RULES but produced crooked curves that aren't fair to judge. So this document
fixes the **rules and intent** that are genuinely decided, and explicitly hands
the **curve geometry and final parameters** to Claude Code, which has the
render loop (rsvg/Playwright → PNG → inspect → correct) and d3 to draw them
cleanly and show real options. Do not judge curves until they're rendered clean.

---

## What the flow line IS

A brand motif: a single calm line that threads *through* the interface — woven
into headers, cards, panels, labels — riding over some blocks and ducking under
others, so it reads as a thread living *in* the material, not drawn on top of it.
It is a **layer above layout**: its path is anchored to real components and
recomputed when layout changes (resize, content, mobile reflow).

It is the same line vocabulary as the loading ensō arc and the landing wave —
one family of calm washi strokes.

---

## SETTLED rules (decided in design discussion — not blind guesses)

1. **No lines from air.** Every stroke's start AND end pass *under* a block. Only
   the middle is ever visible. There is never a floating terminus. A line emerges
   from beneath a card edge and submerges under another block.
2. **Over-and-under weave.** The line rides over some blocks and ducks under
   others — "out of one, vanishing under another." This is the core effect.
3. **Layer above layout.** The line is an overlay anchored to component geometry,
   not hand-placed. It recomputes on resize/reflow so it survives mobile.
4. **Calm washi arcs.** Long, gentle curves — never nervous zigzags. The motion
   is in the frozen brushstroke form, consistent with the static-by-default system.
5. **Static by default; transient draw-on only.** May draw on ONCE at load
   (stroke-dashoffset), then rest. No looping, ever. Respects
   `prefers-reduced-motion` (appears already-drawn, no animation).
6. **Brand mark is separate.** The logo ("flow" wordmark) is a distinct element from the flow line. They are never merged; the line never carries the logo glyph.
7. **Never fights text.** The line must not cross text in a way that harms
   legibility; it lives in margins, gaps, and behind/around content, faint.

## Patterns (the vocabulary)

- **A — between blocks:** emerges under block 1 → rides over the gap → submerges
  under block 2. Both ends hidden.
- **B — duck into inner:** emerges from under a card's edge → crosses over →
  submerges under an inner card/panel. Both ends hidden.
- **Re-emerge:** under A → under B → re-emerges from under B toward the next
  block (the "next" is always another block, never air).
- All patterns obey rule 1 (hidden ends). New patterns must too.

## Tiers of complexity (build in this order)

- **Tier 1 — sectional flow** (landing hero, step connectors): overlay within one
  section, simple anchors. Lowest risk. Start here.
- **Tier 2 — single-component weave** (a label/card/header: line enters, weaves,
  exits within one component group). Self-contained, reusable.
- **Tier 3 — inter-component over/under** (emerges from A, ducks under B across
  the layout). Highest cost/most fragile on reflow. Last.

Each tier is useful alone; don't pay Tier 3 cost until 1–2 are proven.

---

## Build methodology (for Claude Code)

### Anchor contract
A participating block declares where the line enters/exits, always tucked under an
edge. Conceptually:
```
<FlowAnchor edge="top|right|bottom|left" offset="0..1" role="enter|exit|pass" />
```
The block exposes its bounding geometry; anchors are points on its edges where the
line tucks under. A component opts in by declaring anchors; non-participating
components are ignored.

### Geometry
- Collect anchor points (in overlay coordinates) via `getBoundingClientRect` /
  a ResizeObserver on participating blocks.
- Build a smooth curve through them with **d3-shape** (`d3.line().curve(
  d3.curveCatmullRom.alpha(0.5))` or `curveBasis` for calmer arcs) → SVG path `d`.
- Tune curve tension for long, calm washi arcs (render-loop: try alpha/curve
  variants, pick the calmest that still reads as one flowing line).

### Over / under (hidden ends + weave)
Two approaches — Claude Code picks what renders cleanest:
- **Z-layer split:** an `under` SVG (z below blocks) and an `over` SVG (z above);
  the same path drawn in both, each masked to show only its segment.
- **Mask by block silhouette (preferred for clean ends):** the visible (over)
  path is clipped by a mask = the union of block rectangles, so where the line
  crosses a block it's hidden — giving "ducks under" precisely at the block edge,
  including rounded corners. Ends sit inside block bounds so they're never visible.
- Verify in the render loop that ends are fully tucked and joins are seamless
  (this is exactly what blind authoring got wrong).

### Recompute
- Recompute path on ResizeObserver / orientation change (not on scroll — too
  costly and unnecessary). Debounce. On mobile reflow (columns stack), anchors
  move; the curve re-solves. Test at 390 / 834 / 1440.

### Parameters — OPEN, decide on the render loop (not blind)
Render clean variants and choose:
- **Stroke weight:** candidates 1.75 / 2.5 / 3.5 (hairline 1.0 rejected — too thin
  to read). Pick on rendered output.
- **Colour:** `--take` (bamboo, ties to action/brand) vs `--wave` (water, reads as
  a distinct flow motif). Leaning `--wave` so it's a motif not a stray accent —
  but decide rendered, in both themes.
- **Arc amplitude / calmness:** from the curve tension tuning above.
- **Opacity:** faint enough not to fight text; confirm AA isn't harmed where it
  passes near text.

### Tech
- d3-shape (curve), ResizeObserver (anchors), SVG mask/clip (under-effect),
  Blazor **JS-interop** (DOM geometry + d3 in JS; Blazor supplies anchors, JS
  returns the path). Confirm JS-interop boundary against design-system.md.
- Performance budget is relaxed (audience on capable devices) but still: static
  path by default, recompute only on resize, no scroll-driven work, reduced-motion
  honored.

---

## INVARIANT — the flow line is never load-bearing

The flow line is **decoration painted over layout, never the glue holding layout together.**

1. **Layout is independent of the line.** Components are placed solely by their own layout rules. The flow line has zero influence on position, size, spacing, or reflow of any block.
2. **Anchors are one-directional (publish-only).** A component *publishes* anchor points but does **not** know, depend on, or change behaviour based on whether a line actually connects. No component renders differently, sizes differently, or waits on the line.
3. **The line is a consumer, never a director.** The overlay reads anchors and draws over them. It may never move, stretch, hold, or reflow a block to suit itself.
4. **Graceful absence.** If the line cannot lay cleanly — insufficient room, mobile reflow, missing anchors, reduced-motion, render budget — it simply does **not draw on that span**. A missing segment is a valid, silent state, not an error.
5. **Fully removable.** Removing the entire flow-line overlay leaves the interface **identical in function and composition.** The line adds character, never capability or structure.

### Structural test
```
Test: flow-line-is-decorative
  Render any page WITH the flow-line overlay enabled.
  Render the same page WITH the overlay disabled.
  Assert: every component's layout metrics (position, size, spacing) are
          IDENTICAL between the two renders, across 375 / 390 / 430 / 820 / 1024 / 1440.
  Pass = the line changed nothing structural.
  Fail = the line is load-bearing and must be decoupled.
```

Run this on every page that uses the flow line. Failure means an anchor or overlay has leaked into layout.

---

## Acceptance criteria (when Claude Code builds it)
- No visible line ends anywhere — every terminus tucked under a block.
- Weave reads as one continuous thread through the material (over/under correct).
- Curves are clean and calm (no kinks, seamless joins) — verified on render.
- Survives resize and mobile reflow (390/834/1440) without breaking or floating.
- Draw-on once at load max; reduced-motion shows it static; never loops.
- Does not reduce text legibility or contrast (AA holds) in both themes.
- One chosen weight + colour applied consistently; documented as tokens.

## First slice
Tier 1 on the landing: the hero background wave + the process-step connector
(landing-modernization-fix-brief). Prove anchors + d3 curve + draw-on there, then
generalise the anchor contract to Tier 2 components.

## References
- d3-shape curves: https://d3js.org/d3-shape/curve
- `docs/ui/loading-and-progress-spec.md` — ensō arc (same line family)
- `docs/ui/landing-modernization-fix-brief.md` — first place the line ships
- brand-assets flowline mockups — IDEA only; geometry to be drawn clean by Claude Code
