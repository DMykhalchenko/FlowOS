<!-- STATUS: ARCHIVED — non-load-bearing invariant merged into flow-line-system-spec.md (TRC-FLOWLINE-001). Retained as decision trail. -->

# Flow Line System — Addendum 001: Non-load-bearing invariant

Trace ID: TRC-FLOWLINE-001-A001
Extends: flow-line-system-spec.md (TRC-FLOWLINE-001) — does NOT rewrite it
Status: SETTLED invariant. Add to the system's hard rules.

---

## Why this addendum

A risk surfaced in design discussion ("this could become World of Goo"): if the
flow line is allowed to influence layout — if components depend on it, anchor to
it, or move because of it — the decorative motif silently becomes a *load-bearing
structure*. Then any change (resize, reflow, a hidden component, mobile column
stacking) ripples through the web of connections and the layout falls apart. A
decorative through-line must never carry structural weight.

This addendum makes the separation explicit and testable.

---

## INVARIANT — the flow line is never load-bearing

The flow line is **decoration painted over layout, never the glue holding layout
together.** Concretely:

1. **Layout is independent of the line.** Components are placed solely by their own
   layout rules (atomic component contract, layout-contract metrics). The flow
   line has zero influence on position, size, spacing, or reflow of any block.
2. **Anchors are one-directional (publish-only).** A component *publishes* anchor
   points ("a line may enter under my top edge at X, exit under my right at Y")
   but does **not** know, depend on, or change behaviour based on whether a line
   actually connects. Anchors are like an outbound port: declared, never required.
   No component renders differently, sizes differently, or waits on the line.
3. **The line is a consumer, never a director.** The overlay reads anchors and
   draws over them. It may never move, stretch, hold, or reflow a block to suit
   itself. The layout never yields to the line.
4. **Graceful absence.** If the line cannot lay cleanly — insufficient room, mobile
   reflow, missing/!moved anchors, reduced-motion, render budget — it simply does
   **not draw on that span**. A missing line segment is a valid, silent state, not
   an error and not a layout change.
5. **Fully removable.** Removing the entire flow-line overlay leaves the interface
   **identical in function and in composition.** The line adds character, never
   capability or structure.

## Test (proves the line is not structural)

This is the assertion that formally rules out "World of Goo":

```
Test: flow-line-is-decorative
  Render any page WITH the flow-line overlay enabled.
  Render the same page WITH the overlay disabled.
  Assert: every component's layout metrics (position, size, spacing) are
          IDENTICAL between the two renders, across the full device matrix
          (375 / 390 / 430 / 820 / 1024 / 1440).
  Pass = the line changed nothing structural. Fail = the line is load-bearing
         and must be decoupled.
```

Run this on every page that uses the flow line. A failure means an anchor or
overlay has leaked into layout and must be removed before merge.

## Relationship to the existing hard rules

This sits alongside the settled rules in flow-line-system-spec.md (no lines from
air, over-and-under weave, layer above layout, calm arcs, static+transient-once,
brand glyph separate, never fights text). It sharpens "layer above layout" into a
hard, tested guarantee: above layout means *non-load-bearing*, proven by the
render-with/without test.
