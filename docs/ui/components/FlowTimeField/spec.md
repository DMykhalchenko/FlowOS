# FlowTimeField — spec

> **D47 (DEC-351, owner 2026-10-13):** chips by 15 minutes in ранок · день · вечір; the busy by the hall struck through, the crossing the duration toned; the duration as chips; typing by digits (1900 → 19:00); the end moves with the start.

| field | value |
|---|---|
| **Type** | `FlowTimeField` |
| **Source** | [`src/Web/FlowOS.Web/Components/Shared/FlowTimeField.razor`](../../../../src/Web/FlowOS.Web/Components/Shared/FlowTimeField.razor) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Time field (24h hour-grid → minute-grid sheet) · §1 (44px touch target) · §9 (one component, layout by form-factor) |
| **Vocabulary** | *(field variant)* |
| **Board** | `canvas/TimePhone.html`, `canvas/DateTimeDesk.html`, `canvas/PickerRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **shipped** (#6827) — replaced the `HH` + `MM` pair of native `<select>`s shipped in #3421. Owner picked the shape on 2026-10-01 (option B of the research note on #6827). |

A **time-only** field. A line + chevron trigger shows the time as `HH:MM`; tapping it opens a sheet where the
person picks an **hour** from a grid and then a **minute** from a grid. It carries no date and knows nothing
about one — that is the whole reason it exists separately from [FlowDateTimeField](../FlowDateTimeField/spec.md).

## Why this replaced the select pair

The pair of `<select>`s (#3421) was correct about 24h and wrong about everything else a person feels: setting
one time meant opening a browser-drawn list, scrolling 24 rows, then opening a second list and scrolling up to
60 — roughly four actions plus scrolling — and the list itself is the browser's, so its chrome and its
dark-theme colours were never fully ours (#5150/#5151). The grid keeps the one property worth keeping — the
text of every cell is **ours** — and removes the scrolling: **three taps** (open, hour, minute), every
candidate value visible at once.

## Why it is still not a native time input

**A native `<input type="time">` cannot be used on any form factor.** Its 12h/24h presentation follows the
**browser's UI locale**, which the application cannot set for a user — verified live during #3301 against
`lang="uk-UA"`, `uk`, `en-GB` and `de` in Chromium, none of which changed it. So the same field shows `22:00`
to one person and `10:00 PM` to another in a product that is 24-hour everywhere else. **This is a correctness
rule, not a styling preference:** a person who reads `10:00 PM` as `10:00` sets a quiet-hours window twelve
hours away from what they meant, and the only symptom is notifications arriving at the wrong time, days later.

**`FlowDateTimeField` with `TimeOnlyMode` is not a second implementation** — it renders this component.

## API

Unchanged from #3421, so no caller changes.

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Value` / `ValueChanged` | `string?` | `null` | The time as `"HH:mm"`, 24-hour, zero-padded. Supports `@bind-Value`. |
| `Label` | `string?` | `null` | Small label above, per §2. |
| `Name` | `string?` | `null` | Field name; the trigger's `id`. |
| `MinuteStep` | `int` | `1` | Minute granularity. `5` → minute grid `00,05,…,55`. `1` → the 5-minute grid plus a `−1`/`+1` fine step (below). |
| `Disabled` | `bool` | `false` | Reduced opacity, no interaction. |
| `Class` | `string?` | `null` | Extra CSS. |
| `HourLabel` / `MinuteLabel` | `string?` | `null` | Accessible names for the hour and minute steps. |

## Behaviour & states

- **Resting:** a trigger button, §2 line + chevron, no box — `HH:MM` in `--sumi`, ≥44px high (§1), full width of
  its slot. A two-up row (`Від` / `До`) puts two triggers side by side exactly as the select pairs did.
- **Empty `Value`:** the trigger shows `—:—` in `--sumi-3`, never `00:00`, so "not set" stays distinguishable
  from midnight. The dash is `--sumi-3`, not `--sumi-4`: the control is enabled, the dash is real text, and
  `--sumi-4` fails the ink-contrast guard (#3571).
- **Open:** a sheet — bottom sheet below 640px, centred dialog from 640px up, one CSS breakpoint and never a C#
  form-factor branch (§9). It is the same idiom as `OptionPicker`'s Sheet and obeys component-canon §4d: **no
  ×**; it closes by swipe-down and a tap on the scrim, no dock close key (Escape too; from 640px a backdrop click). The
  sheet header shows the working time as two tappable halves `HH` `:` `MM` (the active one toned `--take`);
  tapping a half jumps to its step.
- **Step 1 — hour grid:** 24 cells `00–23`, 6 columns × 4 rows, each ≥44px. The current hour is marked selected.
  Picking an hour sets it and advances to the minute step.
- **Step 2 — minute grid:** the cells `MinuteStep` yields (step 5 → 12 cells, 6 × 2). The current minute is marked.
  Picking a minute **commits and closes**.
- **`MinuteStep=1`:** the grid shows the 5-minute cells; below it a `−1` / `+1` pair nudges the minute by one
  and the sheet stays open until the person confirms with the sheet's primary **Готово**. (The create-a-slot flow
  needs to-the-minute times; a 60-cell grid does not fit a phone.)
- **Emit rule:** `ValueChanged` fires only once **both** halves hold a real value, so a half-entered time is never
  saved. Changing the hour of an already-complete time emits immediately with the old minute kept.
- **Out-of-step values:** a stored `Value` whose minute `MinuteStep` cannot represent (`22:37` under step 5) is
  added to the minute grid as an extra, already-selected cell for that render rather than rounded. Rounding would
  edit a person's saved setting as a side effect of displaying it.
- **Disabled:** trigger disabled, reduced opacity, no interaction.
- **Keyboard:** the trigger opens on Enter/Space; inside a grid the selected (else first) cell is the single tab
  stop and the arrow keys move across it (←/→ by one, ↑/↓ by a row); Enter/Space picks; Esc closes and returns
  focus to the trigger.
- **Dark theme:** all surfaces are tokens (`--paper`, `--sumi`, `--line-1`, `--take`); there is no browser-drawn
  popup left to repaint.

## Touch target (§1)

Trigger and every grid cell are **≥44px** of hit area.

## Intended consumers

- `NotificationsSettingsBody` — personal quiet-hours **From** / **To** (#2861).
- `TenantNotificationDefaultsBody` — the studio-wide twin of the same row.
- `FlowDateTimeField` `TimeOnlyMode` — `CreateSlotPage`'s `slot-start` / `slot-end` (#3943).
- **Not yet:** the calendar+time popup of `FlowDateTimeField` (non-`TimeOnlyMode`) still carries its own
  `.dtf-time-sel` select pair. Folding it in means nesting a sheet inside that popup, which is its own piece of
  design work — tracked as a follow-up rather than risked here.

## Canon cross-references

- **§2** — the Time field row (rewritten by #6827); Select (line + chevron, no box); `OptionPicker` Sheet idiom.
- **§1** — 44px touch target.
- **§9** — one component, layout by form-factor.
- Guarded by `NativeControlChromeGuardTests` (#3389): the component must not reintroduce a native `<select>` or
  `<input type="time">` without the chrome strip.
