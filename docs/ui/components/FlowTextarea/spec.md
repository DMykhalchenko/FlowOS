# FlowTextarea — spec

| field | value |
|---|---|
| **Type** | `FlowTextarea` (`@inherits InputBase<string?>`) |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowTextarea.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (controls) · §4a (the form law) |
| **Mockup** | none — it is `FlowLineField`'s multiline sibling and shares its визуал; see [`FlowLineField`](../FlowLineField/spec.md) |
| **Status** | spec-done (#2446 — shipped in #2202) |

## What it is

**The multiline line-field.** A bottom-line textarea with a floating label and a live grow-underline — the same treatment `FlowLineField` gives a single line, extended over several. It exists because the form law (§4a) has no boxes in it, and the raw `<textarea class="flow-input">` workaround it replaced was a box.

It extends `InputBase<string?>`, so it is a **real form field**: inside an `EditForm` it participates in `EditContext` validation (`.lfa-invalid` + an inline `.lfa-msg`), and outside one the standalone `Value` / `OnValueChange` contract still works. Same backward-compatible shape as `FlowLineField`.

## API

| parameter | type | notes |
|---|---|---|
| `Label` | `string` *(required)* | The floating label. At rest it is the field's prompt and may be a sentence: it wraps inside the field and never passes its right edge; floated, it is a one-line caption above the input, cut with an ellipsis (#8905 — on /settings at 800–900 px the field is 295 px, the bio sentence 438 px). |
| `Placeholder` | `string?` | Optional hint, visible only while the field is empty and focused (the resting label holds the line until then). Null keeps the plain floating label (#7141). |
| `Name` | `string?` | Form field name. |
| `Rows` | `int` = `4` | Visible rows. |
| `Required` / `Disabled` | `bool` | Standard control states. |
| `Value` / `ValueChanged` | `string?` | `@bind-Value` inside an `EditForm` drives inline validation. |
| `OnValueChange` | `EventCallback<ChangeEventArgs>` | The standalone (no-`EditForm`) path. |

## Behaviour

**It binds on `change` (commit/blur), never on `oninput` — and this is a correctness rule, not a preference.** Under Blazor Server every keystroke is a round-trip to the circuit; binding per-keystroke **drops characters** on a slow link. A textarea is where a person writes the longest text in the product, so it is where that defect would be most visible.

**Inside an `EditForm` it joins the form's field registry** (D45-V3, #7649), as [`FlowLineField`](../FlowLineField/spec.md) does: [`FlowFormSummary`](../FlowFormSummary/spec.md) names it and links to its textarea, and a failed submit can focus it (`FocusAsync()`).

## States

`default` · `focus` (grow-underline) · `invalid` (`.lfa-invalid` + `role="alert"` message) · `disabled`. `min-height: 88px` — comfortably over the 44px touch minimum (§1).

## Discrepancies

None found: the component obeys §2/§4a as written, and its one deviation from the naive implementation (change-binding) is a documented Blazor Server constraint rather than a divergence from canon.
