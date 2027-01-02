# FlowDayStrip — spec

| field | value |
|---|---|
| **Type** | `FlowDayStrip` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowDayStrip.razor` (+ `.razor.css`) |
| **Canon** | `component-canon.md` §4a (the flat single choice inside a form); `docs/ui/pages/admin/schedule/new/spec.md` |
| **Board** | `canvas/EventQuick.html`, `canvas/DeskEventQuick.html` — via [`board-index.md`](../../redesign/board-index.md) |
| **Status** | new (#14115); drawn by `EventQuickForm` |

## What it is

One day chosen from a short run of days, usually this week: the short name over the number, in equal parts, 54 px high. A 1 px line runs under the row, a 2 px `--take` line under the chosen day, as in the form toggle of `FlowSegmented`. It is not the calendar: another date is asked beside it («Інша дата», `FlowDateTimeField`).

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Days` | `IReadOnlyList<DateOnly>` | The days of the row, in order. |
| `Selected` | `DateOnly` | The chosen day; a day outside the row leaves it with no choice. |
| `First` | `DateOnly` | Days before it are disabled, not hidden. |
| `LabelledBy` | `string` | Id of the element that names the row. |
| `OnPicked` | `EventCallback<DateOnly>` | The day that was pressed. |

## States and accessibility

`radiogroup` of `radio`; each day is announced with its full date. Weekend names take `--ouchre-ink`, a disabled day `--sumi-3`. The focus ring is the shared one.
