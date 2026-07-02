# FlowSelect — spec

| field | value |
|---|---|
| **Type** | `FlowSelect` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowSelect.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Select (line + chevron) |
| **Vocabulary** | *(field variant)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Washi select — a [FlowLineField](../FlowLineField/spec.md) sibling. Extends `InputBase<string?>` (works standalone via `Value`/`ValueChanged` and inside an `EditForm`). Caller supplies `<option>` as `ChildContent`.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `ChildContent` | `RenderFragment?` | — | `<option>` elements. |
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

- **Desktop open-list is native-only today → unstyled OS chrome.** Add the custom washi listbox render for desktop (mobile stays native). Reference: [FlowLineField/mockup.html](../FlowLineField/mockup.html) + [./mockup.html](./mockup.html). This was the concrete gap smith flagged. (#1882)
