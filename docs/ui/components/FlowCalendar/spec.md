# FlowCalendar — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowCalendar` *(week/month modes)* |
| **Supersedes** | `FlowMonthGrid` + `FlowCalendarGrid` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §5 — Calendar · §4a (Тиждень/Місяць) · TRC-CALENDAR-001 |
| **Vocabulary** | Calendar |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | `brand-assets/pages/15-calendar.html` |
| **Status** | **spec-done** — built (#1958): `FlowCalendar.razor` consolidates month grid + week feed-barrel; `FlowMonthGrid`/`FlowCalendarGrid` retired. Header = ‹ FlowSegmented(Тиждень\|Місяць) ›, quiet selected-date line, no panels |

The calendar — **month grid** and **week** views in one component (§4a: "Тиждень = feed-barrel day list; Місяць = the `FlowCalendar` grid — same data, two representations"). Consolidates `FlowMonthGrid` + `FlowCalendarGrid`.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Mode` | `CalendarMode` | `Month` | `Month` (grid) / `Week` (feed-barrel day list). |
| `LoadItems` | `Func<DateTimeOffset,DateTimeOffset,Task<IReadOnlyList<TItem>>>` | — | **EditorRequired.** Window loader. |
| `OnDateClick` | `EventCallback<DateOnly>` | — | Month: date → drill-in. |
| `OnItemSelected` | `EventCallback<TItem>` | — | Week: item → detail. |
| `EmptyMessage` | `string` | "" | Quiet empty note (calendar keeps its shape). |

`@typeparam TItem : IEventFeedItem`.

## Header controls

Header = **`‹ [Тиждень | Місяць] ›`** — the **Week/Month toggle in the centre**, **paging arrows at the far edges**. The arrows page the period **by month or week per the selected mode**; the toggle switches representation (active = **take colour only, no underline**; vertical divider between the two). Below it, a quiet line shows the **selected date** (e.g. «пн, 15 липня 2026») — *not* a "Today" label. Grouped by alignment — no filled plate/pill; tone + lines only. Cells carry no fill — only the **selected date** is a raised tone.

## Behaviour — Month grid (§5)

- **Rounded day cells separated by a gap** (not a hairline table grid).
- **Day number fixed at the top** of every cell — identical baseline across the row (numbers never shift when event counts differ).
- Below it, **event lines stack vertically**, one per event, **coloured per feed-type** (class `--take` · payment `--ouchre`/`--el` · students `--ai`), **up to 5**; remainder → a small **`+N`**.
- **Today = take number**; the **active date is lifted by tone** (raised tonal plane `--paper-2`/`--sel`), **never a border or shadow**.
- **Drill-in in separate steps:** date → mini-menu (squircle type-icons + text + count) → launch that typed feed. Narrow → bottom-sheet; wide → master-detail; the launched feed never coexists with the calendar on narrow.
- **Mobile:** calendar **full-screen up to the dock** until a date is selected; on selection a **bottom-sheet slides up and pushes the calendar to the top half** (~50/50; never an overlay). Deselect → expands back. The grid **reserves space above the floating dock** (never overlapped, §4a).

## Behaviour — Week

- Feed-barrel day list (perspective day rows), items selectable → detail. Same data as Month.

## Composition

- **Composes:** `FlowFeedItem` (drill-in feed / week rows), `FlowIcon` squircle type-icons (mini-menu), `FlowSegmented` (Week/Month toggle).
- **Composed by:** `/calendar` shell (Host home), the recurrence picker (§4a).

## Discrepancies / backlog

- ~~`FlowMonthGrid` (month) + `FlowCalendarGrid` (week) are two components today → merge to `FlowCalendar` + `Mode`.~~ **Resolved (#1958):** single `FlowCalendar<TItem>` with a `Mode` parameter; both legacy components deleted, both consumers (`/calendar`, `/discover`) migrated.
- ~~Confirm the day-cell event-line colour tokens exist per feed-type (`--take`/`--ouchre`/`--el`/`--ai`).~~ **Resolved with a caveat (#1958):** the tokens exist (`--take`/`--ouchre`/`--ai`), but the generic `IEventFeedItem` contract exposes only `AccentElement` (discipline element), not a feed-type discriminator. Event lines are therefore coloured by **element accent** (`--wood/--fire/--earth/--metal/--water`, falling back to `--take`) — colour is the signal per canon §0. Per-feed-type tinting (schedule→take / payment→ouchre / students→ai) needs a type discriminator added to the item contract; tracked for a follow-up.
