# FlowSwatches — spec

| field | value |
|---|---|
| **Type** | `FlowSwatches` (fill: `FlowSwatchFill`) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowSwatches.razor` (+ `.razor.css`) |
| **Canon** | `component-canon.md` §4a (the flat single choice inside a form) |
| **Board** | `canvas/EventStoryStyle.html`, `canvas/DeskEventStory.html` — via [`board-index.md`](../../redesign/board-index.md) |
| **Status** | new (#14115); drawn by `EventStory` |

## What it is

One colour, or one gradient, of a few: round swatches 44 px across, the chosen one inside a `--take` ring that stands 2 px off it. The colour is data, so it is an SVG fill and never an inline style (the CSP refuses one in a component, #602).

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Items` | `IReadOnlyList<Swatch>` | The name of each colour and its stops: one stop is a plain colour, more are a gradient at 160°. |
| `ActiveIndex` | `int` | The chosen swatch; an index outside the row leaves none chosen. |
| `ActiveIndexChanged` | `EventCallback<int>` | The swatch that was pressed or reached by an arrow. |
| `AriaLabel` / `LabelledBy` | `string?` | What names the group. |
| `ChildContent` | `RenderFragment?` | What stands in the same row after the swatches («Своє фото»). |

## States and accessibility

`radiogroup` of `radio`, one tab stop, arrows go round. Every swatch is announced by its name, never by its colour alone. The focus ring is the shared one, outside the ring of the choice.
