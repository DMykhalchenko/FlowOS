# FlowFormSummary — spec

| field | value |
|---|---|
| **Type** | `FlowFormSummary` (with `FormFieldRegistry`) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowFormSummary.razor`, `FormFieldRegistry.cs` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — fields · `docs/ui/redesign/decisions-D45-validation.md` (D45-V3, V6) |
| **Decisions** | D45-V1…V3 (DEC-348) |
| **Mockup** | the canvas board, not a parallel file: `../../redesign/canvas/ValidationPhone.html` («Перевірте 2 поля: телефон, згода з умовами») |
| **Status** | spec-done (part 2 of #7649) |

The form-level half of validation (D45-V3): **the submit key is always live; pressing it with errors puts the focus on the first field that has one, and, from two errors, a summary on top names the fields with a link to each.** The field-level half — the message under the field, `aria-invalid`, `aria-describedby` — is [`FlowLineField`](../FlowLineField/spec.md) (part 1 of #7649).

## Use

Put `<FlowFormSummary />` **inside** the `EditForm`, above the fields. It takes the `EditContext` the form already cascades; nothing else is passed and no form is restructured. A form that does not carry it behaves as before.

## How it knows the fields — `FormFieldRegistry`

A field joins the registry of its `EditContext` when it is drawn and leaves when it is disposed: `FormFieldRegistry.For(editContext).Register(fieldIdentifier, elementId, label, focus)` returns the handle to dispose. `FlowLineField`, `FlowTextarea` and `FlowDateTimeField` do it themselves. The registry keeps the fields **in the order they were drawn** — which is **not** always the order on the page: a block drawn again (the type block of the membership plan form, swapped between «Назва» and «Ціна» when the type is chosen) registers after its neighbours although it stands between them.

- **Only registered fields are named.** A control that does not register — a time field, a checkbox, a picker — is not in the summary and does not take the focus. The board's «згода з умовами» is such a case until that control registers; the summary then counts and lists fewer fields than the form has errors. This is a known limit, not a defect: a control joins by one `Register` call.
- **The page order is the browser's to say** (`wwwroot/js/form-order.js`, `orderByDocument`): once a submit has produced errors, the summary hands over the invalid fields' input ids and gets them back in document order; that order is what the summary lists and where the focus goes. Asked once per set of invalid fields and again on every new submit (the fields may have moved). **If the browser cannot say** — no script yet, a dropped connection, a failed call — the order of drawing stands, which is right for a form drawn once, top to bottom, and nothing throws.
- **One name per value.** Two controls that edit the SAME value (a date and a time bound to one string, or two date instances) register under one `FieldIdentifier`; the person has one error, so the summary names it once, by the control that stands first on the page. `FlowDateTimeField` in `TimeOnlyMode` does not register at all — it draws `FlowTimeField`, which has no trigger to link to, and the date instance beside it is the one that registers.
- The label is read **when the summary is drawn**, so a field whose label changes (a locale switch) is named correctly.

## Behaviour (D45-V3)

| When | What |
|---|---|
| before the first submit | nothing — no summary, no focus move (D45-V1: not while the person is still typing) |
| a submit (a validation request) ends with **one** invalid field | the focus goes to it; no summary |
| …with **two or more** | the focus goes to the first invalid field **and** the summary appears above the form |
| the person fixes a field | the summary re-reads on every change of validation state: the fixed field leaves the list, and at fewer than two the summary goes away (the focus is not moved again) |
| a new submit | the same again — focus the first invalid, the summary from two |

The focus call is the field's own `FocusAsync()`, so the browser scrolls it into view. Not built here: the «or the form is longer than the screen» clause of D45-V3 (the summary also for one error on a long form) — it needs a measure of the form against the viewport and is a follow-up.

## The summary (the board)

`role="alert"`, drawn once per submit result and re-read live: a box with a terracotta wash and a 1px terracotta border (`--field-error-bg`, `--rose`), radius 12, 13.5px text. The lead «Перевірте N поля:» in terracotta bold, then the fields' labels, each an underlined **link** (`href="#<id>"`, a real anchor) that moves the focus to that field. The lead is a three-form count phrase (`Form.Summary.One/Few/Many`), «Check N fields:» in English.

It is a words-and-links box and never colour alone: the list is the content, the wash only frames it. Hover is inside `@media (hover: hover)`; a link is a native `<a>` with a visible `:focus-visible` ring.

## Accessibility

`role="alert"` announces the summary when it appears; the focus lands on a field whose own message is tied to it (`aria-describedby`), so the first error is read with the field. The summary is not a second copy to read twice: it appears from two errors, when the person needs the overview.

## Composition

**Composes:** nothing visual. **Composed by:** any `EditForm`; `FlowLineField`, `FlowTextarea` and `FlowDateTimeField` register into it.

## Not covered

D45-V1's live re-validation is built, narrowly (D52-X97, #8110): `FlowLineField` and `FlowTextarea` that already show an error re-check 300 ms after the last keystroke (`LiveRevalidation`), and every other field stays on its commit; D45-V6's check is not covered — and D45-V6's check that **the 17 forms keep the typed value after a server error** — both stay on #7649.
