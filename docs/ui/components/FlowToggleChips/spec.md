# FlowToggleChips — spec

| field | value |
|---|---|
| **Type** | `FlowToggleChips` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowToggleChips.razor` (+ `.razor.css`) |
| **Canon** | `component-canon.md` §4a |
| **Board** | `canvas/EventStoryText.html`, `canvas/DeskEventStory.html` — via [`board-index.md`](../../redesign/board-index.md) |
| **Status** | new (#14115); drawn by `EventStory` |

## What it is

Several yes/no choices that do not depend on each other, as a row of chips that wraps: «Показувати: Дата й час · Місце · Ціна». One choice of several is `FlowSegmented`; a single setting is `FlowSwitch`.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Items` | `IReadOnlyList<string>` | The words on the chips. |
| `IsOn` | `Func<int, bool>` | Whether the chip at this index is on. |
| `OnToggled` | `EventCallback<int>` | The chip that was pressed. |
| `AriaLabel` / `LabelledBy` | `string?` | What names the group. |

## States and accessibility

A `group` of `checkbox` buttons at least 44 px high. On: `--take-lo` under `--take-ink` with a `--take` line; off: no fill, `--sumi-2`. The focus ring is the shared one.
