# FlowTimeField — spec

> **D47 (DEC-351, owner 2026-10-13):** chips by 15 minutes in ранок · день · вечір; the busy by the hall struck through, the crossing the duration toned; the duration as chips; typing by digits (1900 → 19:00); the end moves with the start.
>
> **Built in layers 3d-1…3d-3 of #10828 (this spec):** the chips, the three parts of the day, the typed entry, the sheet below 1024 px and the popover from 1024 px (3d-1); the hall at minute precision, `GetHallBusyIntervalsQuery` in Scheduling and `IHallBusyClient` in the Web layer (3d-2; the client reads a whole month at once since #7661, never a day at a time); and the taken and toned chips from `Busy` and `DurationMinutes` (3d-3), asked by the create-class wizard's step «Коли» when the class has a hall of this studio. **Not built, and named so it is not read as done:** the duration chips *inside* the sheet — **decided against (D52-X42): the length stays a row beside the start**, and «the end moves with the start» is the wizard's own (a duration, not an end).

| field | value |
|---|---|
| **Type** | `FlowTimeField` |
| **Source** | [`src/Web/FlowOS.Web.UI/Components/Shared/FlowTimeField.razor`](../../../../src/Web/FlowOS.Web.UI/Components/Shared/FlowTimeField.razor) · the rules (digits, chips, parts of the day) in [`FlowTimeEntry.cs`](../../../../src/Web/FlowOS.Web.UI/Components/Shared/FlowTimeEntry.cs) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Time field (chips, sheet / popover) · §1 (44px touch target) · §9 (one component, the shell by width) |
| **Vocabulary** | *(field variant)* |
| **Board** | `canvas/TimePhone.html`, `canvas/DateTimeDesk.html`, `canvas/PickerRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **shipped** (#6827) as the hour grid → minute grid; **redrawn as the 15-minute chips by the boards in #10828 layer 3d-1** (D47-P3, D52-D1). |

A **time-only** field. A line + chevron trigger shows the time as `HH:MM`; pressing it opens the chips of the day. It carries no date and knows nothing about one — that is the whole reason it exists separately from [FlowDateTimeField](../FlowDateTimeField/spec.md).

## Why it is not a native time input

**A native `<input type="time">` cannot be used on any form factor.** Its 12h/24h presentation follows the **browser's UI locale**, which the application cannot set for a user — verified live during #3301 against `lang="uk-UA"`, `uk`, `en-GB` and `de` in Chromium, none of which changed it. So the same field shows `22:00` to one person and `10:00 PM` to another in a product that is 24-hour everywhere else. **This is a correctness rule, not a styling preference:** a person who reads `10:00 PM` as `10:00` sets a quiet-hours window twelve hours away from what they meant, and the only symptom is notifications arriving at the wrong time, days later. Every chip's text is ours.

**`FlowDateTimeField` with `TimeOnlyMode` is not a second implementation** — it renders this component.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Value` / `ValueChanged` | `string?` | `null` | The time as `"HH:mm"`, 24-hour, zero-padded. Supports `@bind-Value`. |
| `Label` | `string?` | `null` | Small label above, per §2. |
| `Name` | `string?` | `null` | Field name; the trigger's `id`. |
| `MinuteStep` | `int` | `1` | Which chips exist: the quarter hours the step can represent (15 and below → `:00 :15 :30 :45`, 30 → `:00 :30`, 60 → `:00`). A time between the chips is typed; the typed entry refuses a minute the step cannot represent. `1` accepts any minute. |
| `Disabled` | `bool` | `false` | Reduced opacity, no interaction. |
| `Busy` | `IReadOnlyList<TimeBusyDay>?` | `null` | What is taken on each day this time is for (D52-X42): one `TimeBusyDay` per chosen day, with a short label («пт 16.10», null for a single day) and its stretches as minutes of the day (`[from, to)`) with an optional reason (the class that holds it). A chip is taken if it is taken on ANY of the days. A taken chip is struck through and `aria-disabled`; a typed time inside a stretch is refused with the stretch named. Only a caller that knows what the time is for passes it. |
| `EveningFromMinutes` | `int` | `1020` (17:00) | Where **Вечір** begins, in minutes from midnight (D52-X42): the host's «Вечір з» (D18-EV). **Ранок** runs to 12:00 and **День** to this. |
| `DurationMinutes` | `int` | `0` | How long the thing that starts at this time lasts; with `Busy` it tones a chip from which that length would run into the next stretch. `0` counts only the moment itself. |
| `Class` | `string?` | `null` | Extra CSS. |

`HourLabel` / `MinuteLabel` were removed with the hour and minute halves they named.

## Behaviour & states

- **Resting:** a trigger button, §2 line + chevron, no box — `HH:MM` in `--sumi`, ≥44px high (§1), full width of its slot. A two-up row (`Від` / `До`) puts two triggers side by side.
- **Empty `Value`:** the trigger shows `—:—` in `--sumi-3`, never `00:00`, so "not set" stays distinguishable from midnight.
- **The shell is chosen once, when it opens** (the same way `OptionPicker` does, #7658): below **1024 px** a sheet, from **1024 px** a popover under the field. Where the browser cannot be asked (no JS) it is the sheet.
- **The sheet** (TimePhone, PickerRules): `Скасувати · Час · Готово`; three parts of the day — **Ранок** (`00:00–11:45`, it holds the night: quiet hours reach it), **День** (`12:00` to where the evening begins), **Вечір** (from the host's «Вечір з», 17:00 when there is none, to `23:45`) — and below them the chips, four to a row, 44px tall. The sheet opens on the part of the day of the value (the first part when there is none) with the chosen chip filled. A chip is a **draft**: `Готово` applies it and closes; `Скасувати`, a swipe-down, Escape and the scrim leave the value as it was. `Ввести інший час` opens a typed field in the sheet; what is typed last wins over a chip chosen before it. A typed time that is not one stays on screen with its reason and the sheet stays open.
- **The popover** (DateTimeDesk, PickerRules): a combobox — the person **types digits** and the list narrows, or picks a row; **typing wins**. A row is taken at once and the popover closes. Enter takes the row under the cursor; with no row left the typed digits are parsed (a minute between the chips under a one-minute step). Escape closes and returns the focus to the trigger; a press outside closes it. The list shows the whole day by the step, the chosen row marked with a check.
- **Typed entry:** `1900`, `19:00`, `19.00`, `930`, `9:30`, `19`, `9` → a 24-hour time. An hour above 23 or a minute above 59 is «Введіть час, наприклад 19:00»; a minute the step cannot represent (07:15 under a 30-minute step) is «Оберіть час із кроком 30 хв» — each under the field (D45), never a silent rounding.
- **Out-of-step values:** a stored `Value` the step cannot represent (`22:37` under 5) is added to the chips as an extra, already-chosen chip rather than rounded. Rounding would edit a person's saved setting as a side effect of displaying it.
- **Emit rule:** `ValueChanged` fires when a time is applied (`Готово`, a row, Enter) and only with a complete `HH:mm`; nothing is emitted for a cancelled or empty sheet.
- **Taken and toned (board TimePhone, DateTimeDesk):** a chip whose moment lies in a stretch of `Busy` is **struck through**, dashed, `aria-disabled` and carries the reason as its title; the end of a stretch is free (a class may begin when the last one ends). A chip that is free but from which `DurationMinutes` would run into the next stretch is **toned** and stays pressable; once chosen, a note under the chips says into what («Перетнеться з наступним заняттям о 18:00 · Pilates для спини»). **A series (D52-X42, owner):** the chip is struck if it is taken on ANY chosen day, and pressing it does not choose it — one line under the chips says on how many days and which: «Зайнято 2 з 6 днів: пт 16.10 — Вечірня віньяса; …» (the first three, then an ellipsis); for a single day the line is the stretch itself. A legend line («Закреслене — зал зайнятий. Тоноване — …») is drawn only when something is taken. In the popover a taken row is struck through with the word «зайнято», a toned one says «перетин»; pressing a taken row keeps the popover open with the reason. A typed time inside a stretch is refused under the field with its start and end. The single tab stop of the sheet is the chosen chip, else the first chip that can be pressed.
- **Disabled:** trigger disabled, reduced opacity, no interaction.
- **Keyboard:** the trigger opens on Enter/Space and on ↓; a digit opens the popover seeded with it. In the sheet the chosen (else first) chip is the single tab stop and the arrows move across the chips (←/→ by one, ↑/↓ by a row of four, Home/End); in the popover the focus stays in the typing field and ↑/↓/Home/End move the cursor.
- **Dark theme:** all surfaces are tokens (`--paper`, `--paper-1`, `--sumi`, `--line-1`, `--take`); there is no browser-drawn popup.

## Touch target (§1)

Trigger, every chip and every popover row are **≥44px** of hit area.

## Intended consumers

- `NotificationsSettingsBody` — personal quiet-hours **From** / **To** (#2861).
- `TenantNotificationDefaultsBody` — the studio-wide twin of the same row.
- `FlowDateTimeField` `TimeOnlyMode` — `CreateSlotPage`'s `slot-start` / `slot-end` (#3943).
- `HallRulesSheet`, `PremisesHoursPicker`, the create-class wizard's «Коли», the pause time of `EventDetail`.
- **Not yet:** the calendar+time popup of `FlowDateTimeField` (non-`TimeOnlyMode`) renders this component in its footer; the popover of a field inside a popover is its own piece of design work.

## Canon cross-references

- **§2** — the Time field row (chips, sheet / popover); Select (line + chevron, no box); `OptionPicker` popover idiom.
- **§1** — 44px touch target.
- **§9** — one component, the shell by width.
- **D52-D1** — a window never opens a window from 1024 px: the popover, not a centred sheet, in a right-hand panel.
- Guarded by `NativeControlChromeGuardTests` (#3389): the component must not reintroduce a native `<select>` or `<input type="time">` without the chrome strip, and by `FlowSheetPresentationGuardTests` (no `Centered`).
