# FlowDateTimeField — spec

> **D47 (DEC-351, owner 2026-10-13):** no native input remains (the `datetime-local` mode and the two hour / minute `select` go); quick chips, a dot for a class in the hall, a struck-through past day; a phone — a sheet with «Готово», a desktop — a popover with a text field; `FlowDateRange` for a period; the occupancy of a hall by the month is one ranged query.

| field | value |
|---|---|
| **Type** | `FlowDateTimeField` (`InputBase<string?>` contract) |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowDateTimeField.razor` (+ `.razor.css`, ~209 lines) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (controls) · §4a (the form law) · [`../../page-canon.md`](../../page-canon.md) §5 (calendar cells) |
| **Mockup** | none — the desktop popup reuses the §5 calendar cell vocabulary |
| **Status** | spec-done (#2446) |

## What it is

**One field, two mechanisms, chosen by the device — and that split is the whole design.**

`Value` is the native `"yyyy-MM-ddTHH:mm"` string, so it drops into `@bind-Value` exactly like `FlowInput`.

- **Mobile (≤767px): the native picker.** A phone's date wheel is better than anything we would draw — it is thumb-sized, familiar, and localized by the OS. Reimplementing it would be a worse version of a solved problem. Its 12h/24h format follows the device's own locale — the OS owns that choice on mobile.
- **Desktop (≥768px): our own popup** — a §5 calendar grid plus a time control. The browser's unstyled native popover is **never** shown there: it is the one control that would break the surface's whole visual language.
- **The desktop time control is a deterministic 24h `HH:MM` select-pair, not a native `<input type="time">` (#3301).** A native time input renders 12h `03:00 PM` or 24h `15:00` **by the browser's UI locale**, which the app cannot set for a user — verified live: the `lang` attribute (`uk-UA`/`uk`/`en-GB`/`de`) does not change it in Chromium. So inside our own popup that native input was the one remaining native leak (§18) *and* the source of a 12h/24h inconsistency with the 24h fields it sits under. Two `<select>`s (hours `00–23`, minutes `00–59`) joined by a `:` give guaranteed 24h and read as §2 "line + chevron, no box".
  - **Correction (#3374/#3389): the chevron is drawn, not inherited.** This line previously read "the native select arrow *is* the chevron once the box is stripped to a bottom line" — and that is not how the control works. `appearance: none` removes the box **and the arrow together**; they are one native control, not two. So the shipped `.dtf-time-sel` did neither: it stripped nothing, and Safari drew its full system box over the hairline — #3374, filed against a control that #3301 had just created. `.dtf-time-sel` now strips the chrome and paints the same washi chevron `.flow-select` uses, at 10px for a 13px pair. The false premise is recorded rather than quietly replaced, because it is the exact shape epic #3386 is about: a fix producing the next instance of the defect it closed.

## API

| parameter | type | notes |
|---|---|---|
| `Label` / `Placeholder` / `Name` | `string?` | Standard field wiring. |
| `Min` | `string?` | Native `min` — the earliest selectable instant. |
| `Prefilled` | `bool` | Renders the field as already carrying a value (`.dtf-prefilled`): a `--take-lo` wash with 12px of air above and below, bleeding 8px past the text column on both sides, 8px radius (#6727 — it used to sit flush between the rows around it). |
| `Disabled` | `bool` | |
| `Value` / `ValueChanged` | `string?` | The native `datetime-local` string. |
| `TimeOnlyMode` | `bool` | #2732 — the caller has already fixed the DATE half of `Value` (e.g. a calendar day-click) and only the time is still the person's to set. **Renders [`FlowTimeField`](../FlowTimeField/spec.md) — the guaranteed-24h hour-grid → minute-grid sheet (#6827; was a select pair) — on every form factor (#3943)**, replacing both the mobile native `<input type="time">` and the desktop calendar+time popup this mode used to show. The bound value's date component is untouched either way — only `HH:mm` changes. |
| `DateOnlyMode` | `bool` | **#5844 — the mirror of `TimeOnlyMode`: edits only the DATE half of `Value`, leaving whatever time is already there untouched** (defaulting to `09:00`, same as `TimeOnlyMode`'s own `_time` default, when nothing was set yet). Unlike `TimeOnlyMode` this does **not** delegate to a different component — the desktop popup already draws a calendar grid, so `DateOnlyMode` renders the same popup with its `.dtf-foot` time controls suppressed (there is nothing else left in the control to set, so picking a day closes the popup itself rather than waiting on a "Done" that would confirm nothing). **Two `FlowDateTimeField` instances bound to the SAME `Value`** — one `DateOnlyMode`, one `TimeOnlyMode` — split a combined datetime into independent Дата/Початок controls; this is the exact split `TimeOnlyMode`'s own calendar-prefill case already relies on (§4a `CreateSlotPage`), generalized from a `?date=`-only exception into the page's default field shape. **Follow-up (TS-001, #5844) — no native `type="date"` input at all, on any form factor.** The first version swapped the mobile native input to `type="date"`; that input's DISPLAYED value follows the browser's UI locale (uncontrollable from markup), the exact defect #3301 already documented for native `type="time"` — measured live, a Ukrainian-language page showed `09/17/2026` (US month/day order) because the container's locale is `en-US`. `DateOnlyMode` now renders the custom trigger + calendar popup unconditionally (`.dtf-trigger--always` overrides the `≥768px` gate), matching `TimeOnlyMode`'s own "no native input on any form factor" rule and guaranteeing the app's own uk-UA format (`d MMM yyyy`, e.g. `17 вер. 2026`) everywhere. |
| `MinuteStep` | `int` (default `1`) | **#5606** — minute granularity for BOTH the desktop popup's own inline HH:MM select-pair and, when `TimeOnlyMode` is set, the `FlowTimeField` it renders instead (under `MinuteStep=1` that sheet shows the 5-minute grid plus a −1/+1 fine step, #6827). Default `1` gives the full native 00–59 listbox (60 rows); a native `<select>`'s open listbox cannot be height-capped by CSS in any engine, so create-slot passes `MinuteStep="5"` (12 rows) as the only implementable fix for "the minute list is too tall to open comfortably" rather than replacing the native control. A stored off-grid minute (e.g. `:37`, from data written before this or by a caller not opting in) still displays and round-trips unchanged — the step only trims the OPTION list, never rounds a value already held. |

## States

`default` · `focus` · `invalid` (`.dtf-invalid`) · `disabled` · `prefilled`. The popup closes on an **outside click** (a transparent full-screen `.dtf-backdrop` under the popup) or **Escape**. #2826 replaced the old `@onfocusout` close: on a mouse click, focus-out fired on the trigger *before* the day/nav `@onclick` landed, so the first click only closed the popup and selected nothing — the desktop picker needed 2-3 clicks. The backdrop leaves every inside interaction (days, month nav, the time input, Done) untouched. **It is a popover anchored under its field, not a sheet (component-canon §4d, #6851):** no dock key, no dimmed page, no swipe — outside click and Escape are its whole dismissal, and it carries no ×. The time-only mode is the opposite case: it renders `FlowTimeField`, which IS a `FlowSheet`.

**`empty` (#6608).** A value the caller **clears** (a duplicated class opens with no date) empties the control too: `_date` is reset,
so the trigger shows its `Placeholder` in the `dtf-value--empty` style instead of the date it last held. Before this the control only
re-synced from a NON-empty value, so a cleared value left the old date drawn over an empty model value — a form that looked filled in
and refused to save. `_time` is kept: it is only ever written back together with a date the person picks. A page that can open this
control empty passes a `Placeholder` (`CreateSlot.DatePlaceholder`, «Оберіть дату»).

## Discrepancies

- **The desktop time control (`.dtf-time-sel`, the 24h `HH:MM` select-pair) is `min-height: 32px` — below §1's 44px touch-target law.** It sits inside the **desktop-only** popup, where a mouse is the pointer, so in practice it is not a thumb target — but §1 states the rule without a device exception, and the architecture touch-target guard passes only because it does not read this file. Recorded, not silently fixed: either the § grows an explicit "pointer-precision" exception, or the control grows to 44px. **The code and the § disagree today, and this spec says so rather than documenting the code as if it were canon** — which is the entire point of the audit that produced it (#2442). (Was `.dtf-time-input`, a native `<input type="time">`, until #3301 replaced it with the deterministic-24h select-pair.)

## `PendingTime` — a time chosen before any date (#7170)

Two fields bound to one `Value` (Дата in `DateOnlyMode`, Початок in `TimeOnlyMode`) cannot carry a time in a value that has no date, so a time picked first was dropped and the date pick wrote the 09:00 default over it. `PendingTime` / `PendingTimeChanged` (HH:mm) let the field that owns the time report it and the sibling adopt it while `Value` is empty. With a date set it is inert: picking another day keeps the time, as `Commit` always did. `EventTimingFields` and `CreateSlotPage` bind one string to both fields.
