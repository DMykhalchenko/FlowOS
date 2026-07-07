# FlowLineField — spec

| field | value |
|---|---|
| **Type** | `FlowLineField` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Fields & selection (line field) |
| **Vocabulary** | *(field primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) + component-canon §4a (flat line-field form) — the old `brand-assets/pages/controls-showcase.html` is historical (superseded by the ratified §4a flat line-fields, smith 2026-07-07) |
| **Status** | spec-done |

Bottom-line text input with a **floating label** and a **live grow-underline** (TRC-UI-CONTROLS-001). **No box.** The base of the field family — Select / Checkbox / Segmented are its siblings under §2.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Label` | `string` | — | Floating label (also the accessible name — label wraps the input). |
| `Name` | `string?` | `null` | Field name. |
| `Value` | `string?` | `null` | Current value. |
| `Type` | `string` | `text` | Native input type (`text`/`email`/`password`/…). |
| `Autocomplete` | `string?` | `null` | Native `autocomplete`. |
| `Required` | `bool` | `false` | Required. |
| `ForgotLink` | `string?` | `null` | Optional inline «Забули?» link href (password fields). |
| `ForgotLabel` | `string` | — | Link label. |
| `OnValueChange` | `EventCallback<ChangeEventArgs>` | — | Change handler. |
| `AdditionalAttributes` | `Dictionary<string,object>?` | `null` | Splatted onto the input. |

`placeholder=" "` (single space) is intentional — it drives `:not(:placeholder-shown)` for the floating-label state without showing placeholder text.

## Behaviour & states (canon §2)

- **Resting:** bottom line only, `1px --line` (quiet) — never a heavy `--line-1` slab, never a box.
- **Focus:** the take underline **grows `scaleX 0→1` from centre** + minimal glow; label floats above.
- **Filled:** label stays floated (`:not(:placeholder-shown)`).
- **Error:** line + label in `--err` + message below.
- **Disabled:** reduced opacity, no interaction.
- **Search variant:** the same field with a **leading line-icon**.
- Input font-size **≥ 16px** on mobile (no iOS auto-zoom). Touch target ≥ 44px.

## Accessibility

Label wraps the input (implicit association — tapping the label focuses it), so no `id`/`for` wiring. `Required`/error convey state; focus ring is the grow-underline, not an outline.

## Composition

- **Composes:** nothing (native `<input>`).
- **Composed by:** `FlowField` (label+help wrapper), `FlowForm`, auth pages, the editing-surface detail (§4a).

## Discrepancies / backlog

- **`FlowInput` overlaps** — `FlowInput` is a near-duplicate native input that carries the **`InputBase<string?>` / EditContext** wiring (field-level validation inside `EditForm`) that `FlowLineField` lacks. Consolidation target: **one line-field** = FlowLineField's visual + FlowInput's EditContext wiring. Merge with care (migrate `@bind-Value` call sites). See [component-consolidation]. (#1882)
- **`FlowTextarea` gap** — no multiline line-field exists; `ContentBlockEditor` uses a raw `<textarea class="flow-input">` workaround. Add a line-field textarea variant. (#1882)
- **`FlowSelect` open-list unstyled on desktop** — the current `FlowSelect` is native-only (`<select>`), so the *closed* field is washi (line + chevron) but the *open* option list renders OS chrome (unstyled). Canon §2 intends the native picker **on mobile**; on **desktop** the open list must be a **custom washi listbox** (tonal line-rows, selected in `--take`, hairline row-slits — see FlowLineField/mockup.html). → add a desktop custom-listbox render to `FlowSelect`. (#1882)
