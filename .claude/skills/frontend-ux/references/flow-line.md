# Flow Line

Sources: flow-line-system-spec.md (TRC-FLOWLINE-001) + addendum-001 (TRC-FLOWLINE-001-A001)
Status: Rules SETTLED. Geometry/parameters are a render-loop task (not authored blind).

---

## What it is

A brand motif: a single calm line that threads *through* the interface — woven into headers, cards, panels — riding over some blocks and ducking under others. It reads as a thread living *in* the material, not drawn on top of it.

Same line vocabulary as the loading ensō arc and the landing wave — one family of calm washi strokes.

## Hard rules (settled)

1. **No lines from air.** Every stroke's start AND end pass *under* a block. The middle is visible; the termini are always tucked. No floating endpoints.
2. **Over-and-under weave.** The line rides over some blocks and ducks under others — "out of one, vanishing under another."
3. **Layer above layout.** The line is an overlay anchored to component geometry, not hand-placed. Recomputes on resize/reflow.
4. **Calm washi arcs.** Long, gentle curves — never nervous zigzags. Motion is in the frozen brushstroke form.
5. **Static by default; transient draw-on only.** MAY draw on ONCE at load (stroke-dashoffset), then rest. No looping ever. Respects `prefers-reduced-motion` (appears already-drawn, no animation).
6. **Brand mark is separate.** The flow line never carries a glyph; it and the brand mark are distinct elements.
7. **Never fights text.** Must not cross text in a way that harms legibility. Lives in margins, gaps, behind/around content — faint.

## Non-load-bearing invariant (addendum-001 — hard, tested guarantee)

**The flow line is never load-bearing.** It is decoration painted over layout, never the glue holding layout together.

Concretely:
- **Layout is independent of the line.** Components are placed by their own layout rules. The line has zero influence on position, size, spacing, or reflow.
- **Anchors are publish-only.** A component *publishes* anchor points ("a line may enter under my top edge at X") but does NOT know, depend on, or change behaviour based on whether a line connects. No component renders differently or waits on the line.
- **The line is a consumer, never a director.** The overlay reads anchors and draws. It may never move, stretch, hold, or reflow a block.
- **Graceful absence.** If the line cannot lay cleanly — insufficient room, mobile reflow, missing anchors, reduced-motion, render budget — it simply does not draw on that span. A missing segment is a valid, silent state, not an error.
- **Fully removable.** Removing the entire flow-line overlay leaves the interface **identical in function and composition.** The line adds character, never capability or structure.

### The non-load-bearing test

```
Test: flow-line-is-decorative
  Render any page WITH the flow-line overlay enabled.
  Render the same page WITH the overlay disabled.
  Assert: every component's layout metrics (position, size, spacing) are
          IDENTICAL between the two renders, across the full device matrix
          (375 / 390 / 430 / 820 / 1024 / 1440).
  Pass = the line changed nothing structural.
  Fail = the line is load-bearing and must be decoupled before merge.
```

Run on every page that uses the flow line.

## Build tiers (ordered)

- **Tier 1 — sectional flow** (landing hero, step connectors): overlay within one section, simple anchors. Lowest risk. Start here.
- **Tier 2 — single-component weave** (line enters, weaves, exits within one component group): self-contained, reusable.
- **Tier 3 — inter-component over/under** (emerges from A, ducks under B across the layout): highest cost, most fragile on reflow. Last.

Each tier is useful alone. Do not pay Tier 3 cost until Tiers 1–2 are proven.

## Anchor contract

A participating block declares where the line enters/exits, always tucked under an edge:

```
<FlowAnchor edge="top|right|bottom|left" offset="0..1" role="enter|exit|pass" />
```

The block exposes its bounding geometry; anchors are points on its edges where the line tucks under. A component opts in by declaring anchors; non-participating components are ignored.

## Geometry (render-loop task — not authored blind)

- Collect anchor points via `getBoundingClientRect` / ResizeObserver on participating blocks.
- Build smooth curve with **d3-shape** (`d3.line().curve(d3.curveCatmullRom.alpha(0.5))` or `curveBasis` for calmer arcs) → SVG path `d`.
- Over/under via mask by block silhouette (preferred): the visible path is clipped by a mask = union of block rectangles so the line disappears at block edges, including rounded corners.
- Recompute on ResizeObserver / orientation change (not on scroll). Debounce. Test at 390 / 834 / 1440.

**Open parameters (decide on the render loop, not blind):**
- Stroke weight: candidates 1.75 / 2.5 / 3.5 (hairline 1.0 rejected — too thin to read)
- Colour: `--take` (ties to brand) vs `--wave` (distinct flow motif) — decide rendered, both themes
- Arc amplitude / calmness: from curve tension tuning

## Tech stack

d3-shape (curve) · ResizeObserver (anchors) · SVG mask/clip (under-effect) · Blazor JS-interop (DOM geometry + d3 in JS; Blazor supplies anchors, JS returns the path).

## First slice

Tier 1 on the landing: hero background wave + process-step connector (`landing-modernization-fix-brief.md`). Prove anchors + d3 curve + draw-on there, then generalise the anchor contract to Tier 2 components.
