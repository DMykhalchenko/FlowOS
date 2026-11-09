# FlowRadio — spec

| field | value |
|---|---|
| **Type** | `FlowRadio` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowRadio.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Radio (D52-K15) |
| **Vocabulary** | *(field variant)* |
| **Board** | [`NeuControls`](../../redesign/canvas/NeuControls.html) (radio K15, light and dark), [`DeskSpaceBookNeu`](../../redesign/canvas/DeskSpaceBookNeu.html) («Спосіб оплати») — no mockup, the board is the source |
| **Status** | spec-done |

**D52-K15 (owner 09.11):** a radio is a **pressed well 22 px** (`--key-press`, the face of the page, K6c/K6e); the chosen one has a **raised dot 10 px** in `--take` with a soft shadow, light from the top left (K6d); **no outline**. Press = the K12 spring on the dot, the click is `press-sound.js`. The row stays a flat list row — only the control changes. Dark theme: the same shapes on the dark tokens (`--key-raise-dot` is defined for both).

A label-wrapped **native** `<input type="radio">` skinned by `.flow-well` (app.css), so keyboard, form posts and the radio group (the caller's `name`) are the browser's own. Chips, segments and fields are **not** radios and stay flat (K10, K10d).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Checked` | `bool` | `false` | Chosen. |
| `OnSelect` | `EventCallback` | — | Raised when this radio is chosen. |
| `Disabled` | `bool` | `false` | Unavailable: dashed edge, no shadow, muted ink (D41-S4) — never opacity. |
| `Class` | `string?` | `null` | Added to the label, so a page lays its row out. |
| `ChildContent` | `RenderFragment?` | — | The text of the row. |
| *unmatched* | — | — | Goes to the input: `name`, `value`, `id`, `aria-*`. |

## A row that is a button

A choice drawn as a button row (`role="radio"`, `aria-checked`) owns the state itself and draws the same dot with `<span class="flow-radio-mark" aria-hidden="true"></span>` as its first child — the mark follows `aria-checked` of the row (app.css), so the page keeps no dot of its own.

## Census (src/Web, 09.11, #9870)

- **Checkbox:** `FlowCheckbox` is the component (admin matrices, notification settings, discipline rows, learning path); two raw inputs took the skin — the `MeFeedback` hand-over (an SSR form) and the select-all of `DisciplineMultiSelect` (it needs the element for `indeterminate`).
- **Radio, native:** `EventDetail` pay options → `FlowRadio`. `ConversionForm` and `MeFeedback` radios sit inside chips (`.cf-chip`, `.mf-chip`) and the role bar of `ConversionForm` — chips / a segmented bar, flat by K10, left as they are.
- **Radio, button rows (`role="radio"`) that draw a dot of their own** — `PayWaySheet`, `BookingPage`, `MembershipPurchase`, `PaymentDetail`, `DebtDetail`, `RecordPaymentSheet` and the rest — moved to `.flow-radio-mark` in layer 2 of #9870 (`BookingPage`, `MembershipPurchase`, `PayWaySheet`, `PaymentDetail`, `DebtDetail`, `RecordPaymentSheet`, `EnrolSheet`, `FlowCalendar`, `EventWizardWhereStep`). Cards and segments without a dot (`premises-rule`, `sd-plan`, `ev-resched-opt`, `mxs-opt`, `sld-chip`, `trs-seg-opt`, `bh-seg-opt`) are not radios by drawing and stay as they are.
- **Switch vs checkbox (D52-K16a), layer 3:** the seven single on/off checkboxes of the two notification bodies became `FlowSwitch`; the rest of the `FlowCheckbox` uses are a choice of several from a list or an acknowledgement and stay.
