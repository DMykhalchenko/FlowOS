# UI Fitness Analysis

Trace ID: TRC-UI-ELEMENT-INVENTORY-001
Status: 🚧 PENDING — fitness pass not yet run

## Purpose

Assess whether each element on each page is the right choice for that page's archetype and audience, per `ux-foundation.md §4`.

**Input:** `ui-page-element-inventory.md` (verified element composition per page, as of 2026-06-10).  
**Method:** for each archetype, evaluate each element against `ux-foundation.md` criteria.  
**Output:** a fitness verdict (Good / Marginal / Unfit) per element, with an alternative candidate for Unfit cases.

## Status

The inventory pass is complete — see `ui-page-element-inventory.md`.  
The fitness pass is not yet started. When run, results go here (verdict + alternative columns).

## Known priority defects (from inventory)

These elements are already flagged as likely Unfit — the fitness pass should confirm and specify the fix:

| Page | Element | Issue |
|---|---|---|
| `/admin/bookings`, `/admin/memberships` | `FlowInput` filter | Placeholder text shows raw GUID (F6) |
| `/admin/payments`, `/admin/notifications` | `<select>` (native) | Not washi — native select outside canonical `FlowSelect` (iOS-2) |
| `/admin/schedule`, multiple | Datetime display | Raw ISO string in table cells instead of localised datetime |
| `/admin/schedule/new` | Date/time field | Raw ISO input instead of `FlowDatePicker` |
| Multiple admin forms | `FlowForm` container | Full-width instead of canonical ≤640px |
| `FlowInput` resting line | Rendering | Near-invisible ghost controls (contrast too low) |

## Fitness pass template (per archetype)

When executing the fitness pass, for each archetype row:

| Page | Element | Component | Fitness (Good/Marginal/Unfit) | Alternative |
|---|---|---|---|---|
| | | | | |

Reference:
- `ux-foundation.md` — atomic build order, device matrix, ergonomics
- `component-canon.md` — authoritative display rules
- `ui-system-spec.md §4` — archetype definitions
