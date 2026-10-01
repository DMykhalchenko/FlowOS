# FlowFieldRow — spec

| field | value |
|---|---|
| **Type** | `FlowFieldRow` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFieldRow.razor` (10 lines) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — the form law (flat line-fields) · §0 (lines, not boxes) |
| **Mockup** | none — it draws nothing of its own; the §4a line-field it contains is the visual |
| **Status** | spec-done (#2446) |

## What it is

**The two-up row of the form law**, and nothing else: two `FlowLineField`s side by side, split by a vertical hairline (`--line-1`). Початок/Кінець, Місткість/Ціна, Занять/Строк — the pairs a person reads as *one* decision rather than two.

It is ten lines long and has exactly one parameter, and that is the spec's point: **it is not a layout primitive**. It has no gap, no column config, no responsive props to reach for. A form that needs a different shape does not configure this component; it obeys §4a, which does not have that shape.

**Responsive (the one exception, CSS-only — #2887).** A two-up row that pairs **datetime** fields (`.dtf`) collapses to a single column below the `sm` breakpoint (dropping the vertical divider): two full datetime values (`16 Jul 2026, 13:00`) do not fit side by side on a phone, and side-by-side they clipped. This is **not a prop** — it is keyed off the row's own content (`.flow-field-two:has(::deep .dtf)`), so it stays true to "not a layout primitive": the caller configures nothing, and numeric pairs (short values) keep the two-up at every width (§4a).

**Outer spacing (#6723).** The row carries `margin-top: 12px`: its vertical divider otherwise grows straight out of the previous field's underline, and a filled line-field's floating label sits 11px under that line (measured on the event edit form, under «Викладач / Простір»). The datetime row that stacks below `sm` drops that margin — stacked, its fields carry their own 18px above the label. The second line-field's floating label is offset by the same 16px as its input (`left: 16px`), so a resting label no longer sits against the divider — the fix #5792 made for one row on `CreateSlotPage`, lifted to the component.

## API

| parameter | type | notes |
|---|---|---|
| `ChildContent` | `RenderFragment` *(required)* | The two fields. Exactly two — see Discrepancies. |

## Discrepancies

- **"Exactly two" is a convention, not a constraint.** The component renders whatever it is given inside `.flow-field-two`; passing three fields produces a three-up row that no § describes. The name says two and the CSS assumes two; nothing enforces it. Worth a guard only if it ever happens — recorded here so that if it does, the fix is known to be a *canon* decision (does a three-up row exist?) and not a CSS patch.
