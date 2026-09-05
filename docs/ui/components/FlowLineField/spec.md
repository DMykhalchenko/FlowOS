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
| `Hint` | `string?` | `null` | Optional caption rendered **below** the field (e.g. what an SEO meta value is for). Not the place to state a required format — a phone field states its own, in the box (#5116). Never the native `placeholder` attribute — `placeholder=" "` is reserved for the floating-label trick (#4844). |
| `MaxLength` | `int?` | `null` | Hard cap via the native `maxlength` attribute (#4847) — set to the field's persisted column width so a value that would fail `SaveChanges` as a database error becomes unreachable from the form. |
| `CounterThreshold` | `int?` | `null` | Renders a live `N/threshold` character counter below the field (#4847) — the field's **practical** limit (e.g. where a search-engine snippet truncates), deliberately independent of `MaxLength`: a value can sit well under the column width and still be "too long" for what actually shows. Tints `--ouchre-ink` once exceeded; stays under `MaxLength` itself when the field has no separate practical limit. |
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
- **Phone variant (#4830, rewritten by #5116):** `Type="tel"` `Autocomplete="tel"` always paired — `type="tel"` alone already gets the numeric/phone keypad on mobile (no separate `inputmode` attribute needed). **The field produces the international shape; nothing below it asks the person to.** Focusing an empty phone field inserts the default country code `+380`; as the number is typed a national form is substituted into the international one — a leading `0` becomes `+380`, a bare `380` becomes `+380`, and digits typed with no prefix at all are given `+380`. A value the person begins with `+` is **left to them**: any country code stands, because `PhoneNumber` (BuildingBlocks) is deliberately country-agnostic and the field must supply the default, never narrow the domain. **Nor is the default supplied to a number too long to be a national one** — a `+380` national number is nine digits, so digits beyond that arriving without a `+` are an international number that lost its plus in a chat message or a contact card, and they get the plus rather than a country code (`44 7700 900123` → `+447700900123`, not `+380447700900123`, which `PhoneNumber` would have accepted as a well-formed Ukrainian number). The honest limit: a ten-digit national form with a leading trunk `0` is genuinely ambiguous between Ukraine and several other countries, and this field resolves it as Ukrainian. A country picker is the only thing that can do better, and this change does not add one. A field left holding nothing but the prefix is cleared on blur, so an optional phone stays optional. **There is no format caption.** `Common.PhoneFormatHint` is retired — a caption asking for a format the control did not enforce was the whole defect: `PhoneNumber` accepts any 8–15 digits with or without a `+`, so a nationally-typed number was stored uncanonicalized and could never match `ClientRepository.FindByPhoneAsync`'s exact-string lookup from a Telegram contact share (#5116). **A canonical shape at entry is a precondition for that lookup, not the whole of it** — this change does not backfill the rows written before it, and the lookup still compares strings, so a contact share arriving without a leading `+` normalizes to a `+`-less value that cannot equal the `+380…` now stored. Both are tracked separately (#5119); do not read this bullet as a claim that the match is fixed.
- **Why the substitution is allowed to run per keystroke, when nothing else here is.** It is plain client-side JS (`wwwroot/js/phone-format.js`), delegated on `document`. The onchange-only rule below exists because a per-keystroke *round-trip on Blazor Server* resets the box to the lagging parent value and drops characters — the browser rewriting its own input element makes no such round-trip. It is also why the substitution works on the **static-SSR** sign-in and complete-phone-signup forms, which have no circuit and no `IJSRuntime` at all, and why it is a global script rather than a Blazor JS module. On **commit** (blur/change — this component binds on `@onchange`, never `@oninput`) the component still normalizes to the exact shape `PhoneNumber.TryCreate` accepts: separators (spaces, hyphens, parentheses, dots) stripped, a single leading `+` preserved if present. That commit-time pass is the backstop, not a duplicate: it runs on a pasted value and on a value typed with the script blocked. A visibly-wrong value (too short, too long, letters) is caught by it plus the field's own `Required`/validation states above — never a distinct phone-specific error UI.
- **Hint / help caption (#4844).** Optional `Hint` text renders as `<p class="lf-hint flow-muted">` directly under the field — same muted-caption idiom `SignInPage` hand-rolled for the phone format hint, now folded into the component so callers don't repeat the markup. It is **not** the native `placeholder` attribute: `placeholder=" "` is reserved for the floating-label `:not(:placeholder-shown)` trick and must stay a single space, so hint text has nowhere to live but a sibling element. Shown whenever set, independent of validation state (a hint explains the field; an error reports what's wrong with what was typed — both can be true at once).
- **Character counter (`CounterThreshold`, #4847).** Renders `<p class="lf-counter">N/threshold</p>` below the field (below `Hint`, if both are set), tinted `--ouchre-ink` once `N` exceeds `threshold` — a caution tone, not `--rose-ink`: the value is still valid and savable up to `MaxLength`, this only warns that a downstream surface (a search snippet) will cut it. **Updates live, per keystroke** — one of the two things in this component that do, alongside #5116's client-side phone substitution (see the Phone variant note above); the rule they are exceptions to is about round-trips, and neither makes one: it is driven by a private field the `@oninput` handler writes directly, which never touches `CurrentValue`/`CurrentValueAsString` or the `EditContext`, so it carries none of the per-keystroke-reset risk that rule exists to avoid. `MaxLength` (same feature, separate parameter) sets the native `maxlength` attribute instead — a hard cap at the persisted column width, not a counter.
- Input font-size **≥ 16px** on mobile (no iOS auto-zoom). Touch target ≥ 44px.

## Accessibility

Label wraps the input (implicit association — tapping the label focuses it), so no `id`/`for` wiring. `Required`/error convey state; focus ring is the grow-underline, not an outline.

## Composition

- **Composes:** nothing (native `<input>`).
- **Composed by:** `FlowField` (label+help wrapper), `FlowForm`, auth pages, the editing-surface detail (§4a).

## Discrepancies / backlog

- **`FlowInput` overlap — EditContext gap RESOLVED (#2192).** `FlowLineField` now carries the `InputBase<string?>` / EditContext wiring itself (the visual + validation are now one component). Remaining consolidation is **nearly done** — the forms-canon slices (#1976 → #2194–2198) migrated all but three call sites (narrowed, canon-rot sweep #2460): `FlowInput` survives only in `Components/Pages/Admin/Shop/PlaceOrderPage.razor` and `Components/Pages/Admin/Crm/ClientListPage.razor`; `FlowField` only in `Components/Shared/FlowEntityPicker.razor`. Migrate those three, then retire `FlowInput`. (#1882)
- ~~**`FlowTextarea` gap** — no multiline line-field exists; `ContentBlockEditor` uses a raw `<textarea class="flow-input">` workaround.~~ **RESOLVED (#2202)** — `FlowTextarea` shipped and `ContentBlockEditor.razor:47` uses it (canon-rot sweep #2460).
- ~~**`FlowSelect` open-list unstyled on desktop** — the current `FlowSelect` is native-only (`<select>`), so the *open* option list renders OS chrome.~~ **RESOLVED (#1981)** — `FlowSelect.razor:22-45` is the washi combobox + custom listbox (tonal line-rows, selected in `--take`), so #2203's premise is gone. This bullet **contradicted `FlowSelect`'s own spec**, which had already recorded the fix — the two specs disagreed until this sweep (canon-rot sweep #2460).
- **WCAG AA contrast fix (#3393)** — `.lf-label` used `--sumi-4` (a floating label is a real `<label>`, not a placeholder, so 1.78:1/2.04:1 fails WCAG regardless of the resting-state "hint" appearance) and its focused/filled state used `--sumi-3` (2.96:1/3.78:1) — both under 4.5:1. Both states now `--sumi-2`.
- **`Type="date"` is a real, ongoing exception to "no box, only bottom border" (#4802).** Chromium/Safari render a date input's segment text and calendar-picker button inside an internal shadow tree that ordinary `.lf-input` rules mostly don't reach, so the closed-state control still reads as a raw OS widget next to a text `FlowLineField` — measured live on `/practitioner/host-leases/new` (`ProposeHostLeasePage`, itself carrying its own deliberate "native date inputs, never a desktop-style widget" note per its page spec). #4802 tints `::-webkit-calendar-picker-indicator` and neutralizes `::-webkit-datetime-edit-fields-wrapper`'s color — a real, bounded improvement, not full parity: the native calendar POPUP itself is untouched by design. Full style parity with the rest of the product (a styled desktop calendar, native picker kept on mobile) exists today only for date**time** values, via `FlowDateTimeField` — it has no date-only mode. Building one (mirroring its existing `TimeOnlyMode`) is real, scoped work of its own, not smuggled into this fix; track it before converting a `Type="date"` `FlowLineField` to it.
