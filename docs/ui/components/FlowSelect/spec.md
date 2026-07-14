# FlowSelect — spec

| field | value |
|---|---|
| **Type** | `FlowSelect` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowSelect.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Select (line + chevron) |
| **Vocabulary** | *(field variant)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Washi select — a [FlowLineField](../FlowLineField/spec.md) sibling. Extends `InputBase<string?>` (works standalone via `Value`/`ValueChanged` and inside an `EditForm`). Caller supplies an `Options` list (value + label); FlowSelect renders the native `<select>` on touch and a custom washi listbox on desktop from that one source.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Options` | `IReadOnlyList<FlowSelectOption>` | `[]` | **EditorRequired.** The `(Value, Label)` choices — drives both the native `<select>` (touch) and the custom listbox (desktop). |
| `Placeholder` | `string?` | `null` | Shown when nothing is selected: as the desktop **trigger** text, and as a leading empty **native `<option>`** so the touch picker has a prompt instead of defaulting to the first real option (#2766). Never list it in `Options` — that puts it in the desktop listbox as a real, checkmarked choice. |
| `Name` | `string?` | `null` | Field name. |
| `Disabled` | `bool` | `false` | Disabled. |
| `Class` | `string?` | `null` | Extra CSS. |
| *(InputBase)* | — | — | `Value`/`ValueChanged`, `@bind-Value` in `EditForm`. |

## Behaviour & states (§2)

- **Closed:** line + chevron, **no box**; label small above.
- **Open — two form factors** (canon §9: one component, layout by form-factor):
  - **Mobile / touch:** the **native picker** (canon-sanctioned — thumb-friendly OS wheel).
  - **Desktop:** a **custom washi listbox** — tonal `--paper-1` panel, options as **line-rows** (hairline row-slits), hover = faint cell-tone, **selected in `--take` + ✓**. Never the unstyled OS popup.
- Focus/error/disabled inherit the line-field language.

## Accessibility

Native `<select>` semantics on mobile; the desktop custom listbox needs `role="listbox"`/`option`, `aria-selected`, keyboard (↑↓/Enter/Esc, type-ahead).

## Composition

- **Composed by:** admin filters/forms, discipline/type choosers.

## Discrepancies / backlog

- ~~Desktop open-list is native-only → unstyled OS chrome.~~ **Resolved (#1981):** desktop renders the custom washi listbox (mobile stays native); the API moved from `<option>` `ChildContent` to an `Options` list so both renders share one source. Follow-up: type-ahead on the desktop listbox.
