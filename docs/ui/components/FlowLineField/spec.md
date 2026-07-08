# FlowLineField — spec

| field | value |
|---|---|
| **Type** | `FlowLineField` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Fields & selection (line field) |
| **Vocabulary** | *(field primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) + component-canon §4a (flat line-field form) — the old `controls-showcase` reference mockup is historical (superseded by the ratified §4a flat line-fields, smith 2026-07-07) |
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
| `OnValueChange` | `EventCallback<ChangeEventArgs>` | — | Legacy standalone change handler (raw `ChangeEventArgs`), for `Value`/`OnValueChange` call sites that predate the EditContext wiring. |
| `Value` / `ValueChanged` / `ValueExpression` | *(inherited `InputBase<string?>`)* | — | `@bind-Value` binding. Inside an `<EditForm>` this drives field-level validation (#2192). |
| `AdditionalAttributes` | *(inherited)* | `null` | Splatted onto the input. |

**EditContext (#2192).** `FlowLineField` extends `InputBase<string?>`, so `@bind-Value="model.Prop"` inside an `<EditForm>` gives field-level validation — the resting line, floating label and grow-bar tone to `--rose` (`.lf-invalid`) and a `.lf-msg` message renders below. Outside an `<EditForm>` the field is fully backward-compatible: `Value` + `OnValueChange` render unchanged (a self-referential `ValueExpression` fallback satisfies `InputBase` so no validation is shown).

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

- **`FlowInput` overlap — EditContext gap RESOLVED (#2192).** `FlowLineField` now carries the `InputBase<string?>` / EditContext wiring itself (the visual + validation are now one component). Remaining consolidation: migrate the boxed `FlowInput`/`FlowField` form call sites to `FlowLineField` (the forms-canon slices, #1976 → #2194–2198), then retire `FlowInput`. (#1882)
- **`FlowTextarea` gap** — no multiline line-field exists; `ContentBlockEditor` uses a raw `<textarea class="flow-input">` workaround. Add a line-field textarea variant. → **#2202** (split from #2192).
- **`FlowSelect` open-list unstyled on desktop** — the current `FlowSelect` is native-only (`<select>`), so the *closed* field is washi (line + chevron) but the *open* option list renders OS chrome (unstyled). Canon §2 intends the native picker **on mobile**; on **desktop** the open list must be a **custom washi listbox** (tonal line-rows, selected in `--take`, hairline row-slits — see FlowLineField/mockup.html). → **#2203** (split from #2192).
