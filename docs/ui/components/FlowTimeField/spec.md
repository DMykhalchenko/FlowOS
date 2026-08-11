# FlowTimeField — spec

| field | value |
|---|---|
| **Type** | `FlowTimeField` |
| **Source** | [`src/Web/FlowOS.Web/Components/Shared/FlowTimeField.razor`](../../../../src/Web/FlowOS.Web/Components/Shared/FlowTimeField.razor) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Time field (24h select-pair) · §2 Select (line + chevron) · §1 (44px touch target) |
| **Vocabulary** | *(field variant)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | **shipped** (#3421). The canon was authored first, deliberately, and the component was then built against it — the two halves landed as separate reviewable steps, which is why this row read `spec-proposed` for a while. |

A **time-only** field: an `HH:MM` pair of native `<select>`s, guaranteed 24-hour, styled as two §2 line-fields joined by a colon. It carries no date and knows nothing about one — that is the whole reason it exists separately from [FlowDateTimeField](../FlowDateTimeField/spec.md).

## Why this is a new component and not a reuse

Two existing controls look like they should cover this. Neither can, and the reasons are worth stating because they are the reasons the defect recurred.

**A native `<input type="time">` cannot be used on any form factor.** Its 12h/24h presentation follows the **browser's UI locale**, which the application cannot set for a user — verified live during #3301 against `lang="uk-UA"`, `uk`, `en-GB` and `de` in Chromium, none of which changed it. So the same field shows `22:00` to one person and `10:00 PM` to another, in a product that is 24-hour everywhere else. #3301 established this for the desktop date-time popup; #3421 found the same control still in use on the quiet-hours rows, i.e. the rule was fixed on one instance and not the others.

**`FlowDateTimeField` with `TimeOnlyMode` is not the answer either.** Its own spec defines that mode as *"the caller has already fixed the DATE half of `Value`"*, and its `Value` is a `"yyyy-MM-ddTHH:mm"` string — a caller with no date at all would have to synthesise a throwaway one. More decisively: in that mode **mobile renders a native `<input type="time">`**, so reusing it reintroduces the 12h defect on phones, which is the device a person actually sets a quiet-hours window on. The specced control is incapable of fixing the bug on the surface that matters most.

**Why a select-pair is canon-consistent rather than a deviation.** §2 and §9 already sanction the **native picker on touch** for a select, and `FlowSelect` uses exactly that — a `<select>`'s OS wheel is thumb-friendly and desirable. The #898 defect was never the wheel, only the *chrome* the OS drew around the closed control. A pair of `<select>`s therefore keeps everything canon likes about touch pickers while making the **option text ours**, which is what guarantees 24h. Unlike `FlowSelect`, this component needs **no form-factor branch at all**: the same two selects serve touch and desktop.

**This is a correctness rule, not a styling preference.** A person who reads `10:00 PM` as `10:00` sets a quiet-hours window twelve hours away from what they meant, and nothing in the flow shows them the error — the only symptom is notifications arriving at the wrong time, days later.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Value` / `ValueChanged` | `string?` | `null` | The time as `"HH:mm"`, 24-hour, zero-padded. Supports `@bind-Value`. Not a `TimeOnly` so the field composes with the same string-binding idiom as `FlowInput`/`FlowDateTimeField`; callers holding a `TimeOnly` format with `ToString("HH\\:mm")`. |
| `Label` | `string?` | `null` | Small label above, per §2. |
| `Name` | `string?` | `null` | Field name. |
| `MinuteStep` | `int` | `1` | Minute granularity — `1` gives `00–59`, `5` gives `00,05,…,55`. A quiet-hours window wants `5`; do not add a step that cannot represent an already-stored value (see *Out-of-step values*). |
| `Disabled` | `bool` | `false` | Disabled — reduced opacity, no interaction (§2 line field). |
| `Class` | `string?` | `null` | Extra CSS. |

## Behaviour & states

- **Resting:** two selects, each `line + chevron, no box` (§2). Hours `00–23`, minutes per `MinuteStep`, joined by a static `:` in `--sumi-3`. The chrome is stripped (`appearance: none` + `-webkit-appearance: none`) and the washi chevron drawn in its place — the strip removes the box **and** the native arrow together, so the chevron must be drawn, not inherited (the mistake corrected in #3374).
- **Focus:** the focused half's underline tones to `--take`; the other half is unchanged.
- **Disabled:** both halves reduced opacity, no interaction.
- **Touch:** each half opens its own native OS wheel — canon-sanctioned (§9), and the wheel lists *our* 24-hour options.
- **Empty `Value`:** both selects show a placeholder dash (`—`) rather than defaulting to `00:00`, so "not set" is distinguishable from midnight. Emitting `ValueChanged` only once **both** halves hold a real value keeps a half-entered time from being saved. The dash is **`--sumi-3`**, not the dimmer `--sumi-4` this spec and its mockup first carried: the control is *enabled*, so the dash is real text, and `--sumi-4` measures 1.78:1 on paper — the ink-contrast guard rejects it as a text colour (#3571), which is how the original draft was caught in CI.
- **Out-of-step values:** if a stored `Value` has minutes that `MinuteStep` cannot represent (e.g. `22:37` under `MinuteStep=5`), the exact stored minute is added to the option list for that render rather than being silently rounded. Rounding would edit a person's saved setting as a side effect of displaying it.

## Touch target (§1)

Each half is **≥44px** of hit area. This is called out because the existing `.dtf-time-sel` pair inside `FlowDateTimeField`'s desktop popup is `min-height: 32px` — a known, recorded discrepancy with §1 that this component must **not** inherit. `FlowTimeField` is used on ordinary settings rows reachable by thumb, so the §1 rule applies without the "desktop-only, mouse pointer" argument that shields `.dtf-time-sel`.

## Intended consumers

- `NotificationsSettingsBody` — personal quiet-hours **From** / **To** (#2861).
- `TenantNotificationDefaultsBody` — the studio-wide twin of the same row.
- Candidate follow-up, not part of #3421: `.dtf-time-sel` inside `FlowDateTimeField` becomes this component's third consumer, retiring a near-duplicate. Deliberately out of scope — that popup is shipped and verified, and folding it in would put a working control at risk for tidiness.
- **#3943 — and this one is a live defect, not tidiness.** The note above concerns the *desktop* `.dtf-time-sel`, which is already a correct 24h select-pair. Below 768px `FlowDateTimeField` renders the **native `<input type="time">`** instead (`.dtf-native` is hidden only by a `min-width: 768px` rule), and `CreateSlotPage` passes `TimeOnlyMode` on the ordinary create-a-slot-from-a-day-click flow — so a host on a phone still sees `10:00 PM`. This spec predicted it in *Why this is a new component*; enumerating the remaining `type="time"` instances while shipping #3421 found it unfiled, and #3943 now owns it.

## Canon cross-references

- **§2** — Select (line + chevron, no box; label small above); the new **Time field** row; Checkbox/radio staying native.
- **§1** — 44px touch target.
- **§9** — one component, layout by form-factor; the native picker is sanctioned on touch.
- Guarded by `NativeControlChromeGuardTests` (#3389), which discovers every native control under `src/Web` and requires the chrome strip — so this component is covered by that rule the day it is written, without anyone adding a selector for it.
