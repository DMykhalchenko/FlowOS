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

## API

| parameter | type | notes |
|---|---|---|
| `ChildContent` | `RenderFragment` *(required)* | The two fields. Exactly two — see Discrepancies. |

## Discrepancies

- **"Exactly two" is a convention, not a constraint.** The component renders whatever it is given inside `.flow-field-two`; passing three fields produces a three-up row that no § describes. The name says two and the CSS assumes two; nothing enforces it. Worth a guard only if it ever happens — recorded here so that if it does, the fix is known to be a *canon* decision (does a three-up row exist?) and not a CSS patch.
