# AssistRow — spec

| field | value |
|---|---|
| **Type** | `AssistRow` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/AssistRow.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — the feed row law · §0 (lines, not boxes) |
| **Mockup** | none — the row *is* the §6a row; a second drawing of it would be a second source of truth |
| **Status** | spec-done (#2446 — the component shipped long before this spec; written by reading the `.razor` + `.razor.css`, not from intent) |

## What it is

**The one action that wears the row.** Everywhere the product offers a next move inline — an empty feed's suggestion, a settings line, a create-menu entry, a link out of a detail sheet — it is this component, rendered on the **same row law as a real feed item** (§6a: icon avatar · context eyebrow · title · detail · trailing affordance). That is the point: an action is not a button pasted onto a list, it is a row that happens to act.

Two things separate it from an event row, and both are deliberate:

- its title is **take-coloured** — that is what marks a row as *an action* rather than *a fact*;
- it **never takes the «зараз» focus border**. Focus is the scroll-centre law for real event rows; an assist has no place on the time axis and must not pretend to one.

## API

| parameter | type | notes |
|---|---|---|
| `Icon` | `string` *(required)* | `FlowIcon` name for the neutral action avatar. |
| `Title` | `string` *(required)* | The take-coloured action title. |
| `Context` | `string?` | Eyebrow above the title. |
| `Detail` | `string?` | Detail line under the title. |
| `Href` | `string?` | Navigation target — used when `OnClick` is not set. |
| `OnClick` | `EventCallback` | When set, the row renders as a `<button>` instead of an `<a>`. |
| `Menu` | `bool` | The row opens a menu/dialog → `aria-haspopup="dialog"`. |
| `Trailing` | `RenderFragment?` | **Replaces the chevron.** A «Змінити» button, a switch, a value — this is what turns a navigable row into an inline-action / self-saving settings row (§6a, and the settings law §5a: each row saves itself). |

## Element, by the three shapes it takes

The wrapper is chosen from the parameters, and the choice is a correctness question, not a style one:

| shape | when | why |
|---|---|---|
| `<button>` | `OnClick` is set | An action that stays on the page is a button, and `aria-haspopup` tells a screen reader it opens something. |
| `<div class="asr asr--static">` | `Trailing` is set and there is no `Href` | The row itself is **not** interactive — the *trailing control* is. A `<button>` wrapper around a nested `<button>`/switch is invalid HTML, so the wrapper is inert and the control inside it does the acting. |
| `<a>` | otherwise | A row that goes somewhere is a link, and a link is what the browser already knows how to open in a new tab. |

## States

`default` · `hover` · `focus-visible` · `active` — and **no disabled state**: an assist that cannot be acted on is not rendered. Touch target is `min-height: 44px` (§1). The chevron is the row's *"this opens something"* affordance and is replaced, not accompanied, by `Trailing`.

## Discrepancies

- **No `disabled` shape exists.** §1 asks every interactive element to implement `disabled`; this one does not, and that is arguably right (an unavailable next-move should be absent, not greyed), but the § does not say so. Recorded rather than resolved: it is a canon question, not a component bug.
