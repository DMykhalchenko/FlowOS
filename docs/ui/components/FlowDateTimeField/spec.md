# FlowDateTimeField — spec

> **D47 (DEC-351, owner 2026-10-13):** no native input remains (the `datetime-local` mode and the two hour / minute `select` go); quick chips, a dot for a class in the hall, a struck-through past day; a phone — a sheet with «Готово», a desktop — a popover with a text field; `FlowDateRange` for a period; the occupancy of a hall by the month is one ranged query.

| field | value |
|---|---|
| **Type** | `FlowDateTimeField` (`InputBase<string?>` contract) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowDateTimeField.razor` (+ `.razor.css`, ~209 lines) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (controls) · §4a (the form law) · [`../../page-canon.md`](../../page-canon.md) §5 (calendar cells) |
| **Mockup** | none — the desktop popup reuses the §5 calendar cell vocabulary |
| **Status** | spec-done (#2446); D47 slices 1–2 — native inputs removed, quick days, struck past, «пт, 16 жовтня» (#7659) |

## What it is

**One field, one mechanism, on every device (D47-P1, #7659).** The trigger opens our own calendar popup; the native `datetime-local` input and the two hour / minute `select`s are gone. The OS date wheel this spec used to prefer on a phone is not used any more: a native date or time input paints its value by the browser's UI locale, which the app cannot set (measured live: «09/17/2026» on a Ukrainian page, «03:00 PM» in the old popup), so one control with one uk-UA format replaces two.

`Value` is still the `"yyyy-MM-ddTHH:mm"` string, so it drops into `@bind-Value` exactly like `FlowInput`.

- **The calendar** — the §5 calendar cell vocabulary, Monday first, the same on a phone and on a desktop.
- **The time half is [`FlowTimeField`](../FlowTimeField/spec.md)** — the guaranteed-24h hour grid → minute grid, in the popup footer next to «Готово». It replaces the `HH:MM` select pair (#3301), which is retired with `.dtf-time-sel`.
- **Quick days (D47-P2, #7659 slice 2).** Above the month, three line-bordered chips: **Сьогодні · Завтра · the nearest Saturday** («Сб, 17» — the first Saturday after today). A chip is a day pick, so it obeys `Min` exactly as a day cell does (disabled, not hidden) and `DateOnlyMode` closes the popup on it. Chips are 44px tall: the popup is one control on every width now, so it is a thumb target.
- **The past is struck through, never hidden (D47-P2).** A day before today carries `dtf-day--past` (a 1px `line-through`); whether it can still be picked is `Min`'s decision, not the strike's.
- **The field reads «пт, 16 жовтня» (D47-P5).** Weekday, day, genitive month, then `, HH:mm` in the combined mode; the **year is added only when it is not this year**, or «16 жовтня» in a field would silently mean this October (a deliberate addition to the board, which shows a current-year date only).
- **A dot for a class in the chosen hall (D47-P2, #12776; board `DatePhone`).** A 5px dot in `--take` under the number of a day that has a class in the hall, and a legend row under the grid («є заняття в цьому залі» · «закреслене — минуле»). Drawn only when the caller passes `BusyDaysLoader`; without it no dot, no legend and no read. The loader is called with the first day of a month and answers the days of that month with a class; the field asks **once per month it shows** (opening it, paging, a day pick that lands in another month) and keeps the answer, so paging back asks nothing. Only days of the shown month are dotted (the grid's days of the neighbouring months were not read). A read that fails draws no dot and does not stop the pick. A dotted day's accessible name carries the legend text. The dot on the chosen day stays `--take` on the lifted `--paper-2` cell: the board draws the chosen day filled, which this field does not (selection is lifted by tone, §5), so the light dot of the board has no counterpart here.
- **Still to come under #7659:** 15-minute chips by ранок · день · вечір, typing by digits (`16.10`, «завтра»), `FlowDateRange`, the `role="grid"` keyboard model (PgUp/PgDn, Home/End), the «за київським часом» note on a foreign zone. **Confirmed by the owner, 2026-10-16 (D47-P5, #7825):** the «year only when it is not this year» rule above stands, and a typed year is kept as entered.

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
| `BusyDaysLoader` | `Func<DateOnly, Task<IReadOnlySet<DateOnly>>>?` | **#12776 (D47-P2)** — the days with a class in the chosen hall, one month per call (the argument is the month's first day); `null` draws no dot and no legend. Fed from `IHallBusyClient.ForMonthAsync` by a caller that has a hall; no caller does yet. |
| `MinuteStep` | `int` (default `1`) | **#5606** — minute granularity of the [`FlowTimeField`](../FlowTimeField/spec.md) the field renders — in `TimeOnlyMode` and, since #7659, in the popup footer too (under `MinuteStep=1` that sheet shows the 5-minute grid plus a −1/+1 fine step, #6827). A stored off-grid minute (e.g. `:37`) still displays and round-trips unchanged — the step never rounds a value already held. |

## States

`default` · `focus` · `invalid` (`.dtf-invalid`) · `disabled` · `prefilled`. The popup closes on an **outside click** (a transparent full-screen `.dtf-backdrop` under the popup) or **Escape**. #2826 replaced the old `@onfocusout` close: on a mouse click, focus-out fired on the trigger *before* the day/nav `@onclick` landed, so the first click only closed the popup and selected nothing — the desktop picker needed 2-3 clicks. The backdrop leaves every inside interaction (days, month nav, the time input, Done) untouched. **It is a popover anchored under its field, not a sheet (component-canon §4d, #6851):** no dock key, no dimmed page, no swipe — outside click and Escape are its whole dismissal, and it carries no ×. The time-only mode is the opposite case: it renders `FlowTimeField`, which IS a `FlowSheet`.

**`empty` (#6608).** A value the caller **clears** (a duplicated class opens with no date) empties the control too: `_date` is reset,
so the trigger shows its `Placeholder` in the `dtf-value--empty` style instead of the date it last held. Before this the control only
re-synced from a NON-empty value, so a cleared value left the old date drawn over an empty model value — a form that looked filled in
and refused to save. `_time` is kept: it is only ever written back together with a date the person picks. A page that can open this
control empty passes a `Placeholder` (`CreateSlot.DatePlaceholder`, «Оберіть дату»).

**Inside an `EditForm` it joins the form's field registry** (D45-V3, #7649), as [`FlowLineField`](../FlowLineField/spec.md) does: its trigger button carries an id, [`FlowFormSummary`](../FlowFormSummary/spec.md) names it and links to that trigger, and a failed submit can focus it (`FocusAsync()`). Not in `TimeOnlyMode`, which draws `FlowTimeField`: that instance edits the same value as the date instance beside it, and the summary names one control per value.

## Discrepancies

None open. The 32px `.dtf-time-sel` select pair that stood here (below §1's 44px law) is gone with the select pair (#7659); the time control is now `FlowTimeField`, whose cells follow §1.

## `PendingTime` — a time chosen before any date (#7170)

Two fields bound to one `Value` (Дата in `DateOnlyMode`, Початок in `TimeOnlyMode`) cannot carry a time in a value that has no date, so a time picked first was dropped and the date pick wrote the 09:00 default over it. `PendingTime` / `PendingTimeChanged` (HH:mm) let the field that owns the time report it and the sibling adopt it while `Value` is empty. With a date set it is inert: picking another day keeps the time, as `Commit` always did. `EventTimingFields` and `CreateSlotPage` bind one string to both fields.
