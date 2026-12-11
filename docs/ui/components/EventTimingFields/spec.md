# EventTimingFields — spec

> **Retired (#10828 layer 7f-3b, 2026-12-11):** the component is deleted. Its only caller was the venue-less flat form `/practitioner/events/new`, deleted in the same layer; the event wizard asks the date and time itself (step «Коли», board `EventWhen`).

| field | value |
|---|---|
| **Type** | `EventTimingFields` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/EventTimingFields.razor` (+ `.razor.css`) |
| **Canon** | component-canon §4a (event form), #5844's Дата · Початок | Тривалість shape — lifted, not redesigned |
| **Mockup** | the timing rows of `../../pages/practitioner/events/new/mockup.html` (the studio form's are in `../../pages/admin/schedule/new/mockup.html`) |
| **Status** | new (#6650) |

## What it is

The timing block of an event form: **Дата** (date-only) · **Початок** (time-only, 5-minute steps) | **Тривалість** (chip row), with the
computed end as a hint line («до 09:00 · змінити вручну»). It exists so the venue-less create and edit forms carry the *same* block as
`/admin/schedule/new` instead of a second shape; the studio page's own inline copy (`CreateSlotPage.razor`, #5844) is unchanged and folding
it onto this component is a follow-up.

## API

| parameter | type | notes |
|---|---|---|
| `Start` / `StartChanged` | `string?` | wall-clock `yyyy-MM-ddTHH:mm` — Дата and Початок both edit this one value (the date half / the time half) |
| `End` / `EndChanged` | `string?` | wall-clock, same format; **derived** from `Start` + Тривалість unless the manual Кінець is on |
| `Min` | `string?` | day-granularity floor of Дата (the domain refuses a past start on create; this is the picker's courtesy) |
| `Prefilled` | `bool` | §4a calendar-prefill highlight on Дата |
| `NamePrefix` | `string` | `event` → inputs `event-date`, `event-start` (`-h`/`-m` selects), `event-end` |
| `DefaultDuration` | `TimeSpan?` | the length to use while `Start` is blank (a clone keeps the source's length, #6608) |

## Behaviour

- **Тривалість drives Кінець.** Picking a chip, or moving Дата/Початок, sets `End = Start + duration` and reports it through `EndChanged`;
  moving Початок keeps the same duration rather than a fixed hour. Chips: 30 · 45 · 60 · 75 · 90 · 120 хв.
- **The chip follows the values the page holds.** Selected chip = `End − Start` whenever both are set, so an edit page or a late-loaded clone lands
  on the right one. A stored length that is **not** a standard chip is shown as an extra, selected chip — a value someone chose is never rounded
  to the nearest standard one. (The studio form opens its manual override for the same case; the venue-less forms have no reason to hide it.)
- **«змінити вручну»** reveals the raw Кінець picker (full date-time, correct across midnight) and hands `End` to it; the «Тривалість» link
  beside it turns the override off and recomputes `End` from the selected chip.
- **Blank `Start`** (a clone opens with no date): no end is derived; `DefaultDuration` selects the chip, and the first date pick derives `End`.
- Times are wall-clock strings, so adding minutes needs no timezone conversion; the page converts to UTC at its own boundary.

## Not part of it

Validation messages for the two datetimes: the pages check start/end in their own save path and report inline (the component binds to its own
parameters, not to the page's `EditContext` model).


## Time survives the date (#7170)

Дата and Початок are two `FlowDateTimeField`s bound to one `Start` string, and a string without a date cannot hold a time. The time a person set first used to be dropped, and picking the date wrote the 09:00 default over it. Now the field that owns the time reports it through `PendingTime` (bound to a field of this component, shared by both), and the date field adopts it while `Start` is still empty. With a date already set nothing changes: picking another day keeps the time, as `Commit` always did.
