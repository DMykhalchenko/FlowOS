# ResetLink — spec

| field | value |
|---|---|
| **Type** | `ResetLink` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/ResetLink.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §0 (lines, not boxes) |
| **Board** | [`DeskSpace`](../../redesign/canvas/DeskSpace.html) — «Скинути» in the filter row |
| **Status** | built (#8765, audit T8 → `redesign/audit-item-styles-2026-10-27.md` §2.9) |

## What it is

**The one «Скинути».** Every control that takes a narrowing back to «all» is this component: underlined 13/600 take-ink text, 36px tall, no box, a 44px touch target (the `::after` extends the hit area by 4px above and below). It replaced four hand-built variants — `.ff-reset`, `.ff-pop-all` (FlowFilter), `.fd-period-line-action` and `.fd-empty-action` (FeedPage).

## API

| parameter | type | notes |
|---|---|---|
| `OnClick` | `EventCallback` *(required)* | What the reset does. |
| `ChildContent` | `RenderFragment` *(required)* | The label («Скинути», «Усі», «Усе»). |
| `Class` | `string?` | Extra class — a layout slot or a test hook, never a restyle. A parent positions it with `::deep`. |

## Rules

- No second visual variant. A reset that needs to look different is not a reset.
- Focus: the focus ring, offset 2px.
