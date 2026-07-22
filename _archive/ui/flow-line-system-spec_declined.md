# Flow-Line System Spec — DECLINED

Trace ID: (none assigned — declined before trace assignment)
Status: **DECLINED** — this system will not be implemented.

## Decision

The decorative flow-line system (non-load-bearing curved SVG lines as ambient decoration on surfaces) was explored and declined. The addendum that triggered the decline is at:

`docs/_archive/flow-line-addendum-001-non-load-bearing.md`

## Why declined

- Adds visual complexity without functional value.
- Conflicts with "lines, not boxes" and "boundaries by tone" laws in `component-canon.md §0` — load-bearing lines are interactive/structural; non-load-bearing decorative lines contradict the restraint principle.
- Implementation cost is non-trivial (responsive positioning, dark-mode, reduced-motion).

## What to use instead

Depth and zone separation: tonal steps (`--paper → --paper-1 → --paper-2`) and frosted glass (`backdrop-filter: blur`). See `component-canon.md §0` (law 2) and `page-canon.md §2` (layout law, fading-line separator between dock and window).
