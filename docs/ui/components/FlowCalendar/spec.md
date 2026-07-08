# FlowCalendar — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowCalendar` *(week/month modes)* |
| **Supersedes** | `FlowMonthGrid` + `FlowCalendarGrid` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §5 — Calendar · §4a (Тиждень/Місяць) · TRC-CALENDAR-001 |
| **Vocabulary** | Calendar |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | [`../../pages/calendar/mockup.html`](../../pages/calendar/mockup.html) *(ratified 2026-07-07; supersedes the retired `15-calendar` reference mockup)* |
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
| `Role` | `CalendarRole` | `Consumer` | Selects the day-menu's last item: `Creator` (teacher/host) → «Створити заняття» pre-dated to the day (`/admin/schedule/new?date=`); `Consumer` (student) → «Знайти заняття» (`/discover`). |

`@typeparam TItem : IEventFeedItem`. The day mini-menu's **last item is a role-specific assist** (§5): a creator gets a «Створити заняття» row that opens the create form pre-dated to the selected day; a consumer gets a «Знайти заняття» row into discovery.

## Header controls

Header = **`‹ [Тиждень | Місяць] ›`** — the **Week/Month toggle in the centre**, **paging arrows at the far edges**. The arrows page the period **by month or week per the selected mode**; the toggle switches representation (active = **take colour only, no underline** — the shared `FlowSegmented` default underline is suppressed and the active label tinted instead; vertical divider between the two). **Above** the toggle sits a quiet line naming the **period — the month name + year** (e.g. «Липень 2026», per the ratified mockup; repositioned above the toggle 2026-07-08 at owner request), *not* just the year and *not* a "Today" label; the selected day's full date reads in the day-detail inspector, not repeated as a header line (#2068). Grouped by alignment — no filled plate/pill; tone + lines only. Cells carry no fill — only the **selected date** is a raised tone.

## Behaviour — Month grid (§5)

- **Rounded day cells separated by a gap** (not a hairline table grid).
- **Day number fixed at the top** of every cell — identical baseline across the row (numbers never shift when event counts differ).
- Below it, **event lines stack vertically**, one per event, **coloured per feed-type** via `IFeedItem.Kind` — schedule `--take` · payment `--ouchre` · students `--ai`; other kinds fall back to the discipline element accent — **up to 5**; remainder → a small **`+N`**.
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
- ~~Confirm the day-cell event-line colour tokens exist per feed-type (`--take`/`--ouchre`/`--el`/`--ai`).~~ **Resolved (#1958, extended):** the tokens exist (`--take`/`--ouchre`/`--ai`) **and** the contract now carries the feed-type discriminator. `IFeedItem.Kind` (enum `FeedItemKind`: `Schedule`/`Payment`/`Student`/`Content`/`Membership`/`Other`) is set by every adapter, and the month-grid lines colour **per feed-type**: schedule→`--take`, payment→`--ouchre`, students→`--ai`. §5 dictates a type colour only for those three; other kinds keep the discipline element accent (`--wood/--fire/--earth/--metal/--water`, falling back to `--take`).
