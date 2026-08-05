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
| `OnDateClick` | `EventCallback<DateOnly>` | — | Month: date → opens the day-panel (that day's classes as rows). |
| `OnItemSelected` | `EventCallback<TItem>` | — | A **class** was selected (a week row, or a row in the month day-panel) → the host opens **EventDetail**. |
| `EmptyMessage` | `string` | "" | Quiet empty note (calendar keeps its shape). |
| `Role` | `CalendarRole` | `Consumer` | Selects the day-menu's last item(s): `Creator` (teacher/host) → three event-type rows (Заняття · Серія · Майстер-клас), each pre-dated to the day and typed (`/admin/schedule/new?date=&type=`) — **hidden when the selected day is in the past** (#3234; a calendar create pre-dated to a past day would schedule a class that already happened. Today itself is not past. Originally calendar-affordance only, when backdating was still reachable elsewhere (#2836) — superseded 2026-07-28 (#3351): the domain itself now refuses a past start on create (`schedule.slot_start_in_past`), so this restriction now matches the domain rather than being the only thing enforcing it. A creator on a past day gets NO rows, not the consumer «Знайти»); `Consumer` (student) → «Знайти заняття» (`/discover`), not gated by date. |

`@typeparam TItem : IEventFeedItem`. The day-panel's **last item(s) are a role-specific assist** (§5): a consumer gets a single «Знайти заняття» row into discovery. **A creator gets a single «Додати подію» row** (#3304, owner ruling 2026-07-28) opening the create form pre-dated to the selected day (`?date=`), with the event type chosen **inside** the form. It previously offered the same three event-type choices the feed's `CreateMenu` did (Заняття · Серія · Майстер-клас, `?type=`); that menu is retired and its vocabulary now lives in one place, the form's own type control — see `../CreateMenu/spec.md` for why. The calendar is a creator's desktop too (owner framing, live report 2026-07-14): it must not offer a narrower create path than the feed does — which is now automatic rather than maintained, since both offer the same single row into the same form, and the three types are reachable from inside it either way. The `Feed.EventType*` strings the calendar used to render are not duplicated anywhere now: the form's type control resolves those same PublicResource keys. **The assist row renders through the shared `AssistRow` component (#2906)** — the very component the feed's create affordance uses — not a calendar-local button: the calendar is the grid projection of the feed (see `pages/calendar/spec.md` → *Parity*), so its create-triggers share the feed's row-law, not a copy of it. (The bespoke `.fcal-assist` / `.fcal-type-*` day-menu markup this replaced is retired.)

Each create row also opens the target form with the day's date **already fixed** — see `CreateSlotPage`'s time-only picker note in `../../pages/calendar/spec.md` (or the create-slot page's own spec if one exists) for how the Start/End fields respond to that context (time-only, not a full date+time re-pick).

**Selecting a class opens EventDetail, not a typed feed (ratified, smith 2026-07-08, #2245 — supersedes the "type-menu → typed feed of the day" drill this spec used to describe).** In both representations the terminal click is a **single class**, and it opens the [`EventDetail`](../EventDetail/spec.md) panel (Title · price · booking CTA) — the host wraps `FlowCalendar` in a `FlowMasterDetail` (`Sheet="true"`) and renders `EventDetail` in its `Detail` slot on `OnItemSelected`, exactly as `pages/me/feed` does. FlowCalendar itself is generic (`TItem`) and never references EventDetail — it only raises the selected item.

## Header controls

Header = **`‹ [Тиждень | Місяць] ›`** — the **Week/Month toggle in the centre**, **paging arrows at the far edges**. The arrows page the period **by month or week per the selected mode**; the toggle switches representation (active = **take colour only, no underline** — the shared `FlowSegmented` default underline is suppressed and the active label tinted instead; vertical divider between the two). **Above** the toggle sits a quiet line naming the **period — the month name + year** (e.g. «Липень 2026», per the ratified mockup; repositioned above the toggle 2026-07-08 at owner request), *not* just the year and *not* a "Today" label; the selected day's full date reads in the day-detail inspector, not repeated as a header line (#2068). Grouped by alignment — no filled plate/pill; tone + lines only. Cells carry no fill — only the **selected date** is a raised tone.

## Behaviour — Month grid (§5)

- **Rounded day cells separated by a gap** (not a hairline table grid).
- **Day number fixed at the top** of every cell — identical baseline across the row (numbers never shift when event counts differ).
- Below it, **event lines stack vertically**, one per event, **coloured per feed-type** via `IFeedItem.Kind` — schedule `--take` · payment `--ouchre` · students `--ai`; other kinds fall back to the discipline element accent — **up to 5**; remainder → a small **`+N`**.
- **Today = take number**; the **active date is lifted by tone** (raised tonal plane `--paper-2`/`--sel`), **never a border or shadow**.
- **Drill-in in separate steps:** date → **day-panel listing that day's classes as feed rows** (person-focus row law, §6) + the role-specific assist row(s) (a consumer's single «Знайти заняття», or a creator's three event-type rows, #2732) → selecting a class raises `OnItemSelected` (the panel closes) → the host opens **EventDetail**. Narrow → bottom-sheet; wide → master-detail; the detail never coexists with the day-panel on narrow (only one is open at a time). *(Pre-#2245 the panel was a type-group mini-menu that launched a typed feed of the day — retired: the terminal target is now a single class's EventDetail.)*
- **Mobile:** calendar **full-screen up to the dock** until a date is selected; on selection a **bottom-sheet slides up and pushes the calendar to the top half** (~50/50; never an overlay). Deselect → expands back. The grid **reserves space above the floating dock** (never overlapped, §4a).

## Behaviour — Week

- **Flat** day-grouped list (#2938, owner ruling 2026-07-17): rows fade by **opacity alone** as they leave the scrollport centre — **no perspective / rotateX / scale**. The 3D barrel distorted real content, the same reason the Стрічка feed dropped its own in #2382; Week had kept the retired barrel. A soft top/bottom mask (edge fade) stays. Items selectable → **EventDetail** (via `OnItemSelected`). Same data as Month.
- The **header** (period label · Тиждень/Місяць toggle · nav arrows) is **pinned** — it stays put while the week list scrolls beneath it (#2938: the whole top block used to scroll away).
- **The fade floors at `.68`, and the number is derived, not chosen (#3576, component-canon §6a-floor).** Row opacity composites the row's **text**, so the deepest rung is the lowest alpha at which `--sumi` still clears AA 4.5:1 on `--paper` — `.674` light / `.513` dark. `fcal-depth` shipped at `.28`, where a row's ink measures **1.42:1 light / 1.56:1 dark** (measured live on `/calendar`), and both static branches below held the week list at `.5`. One keyframe set drives the week list **and** the day-panel rows, so the floor governs both. When the depth cue needs more separation than `.68→1` gives, it comes from the `fcal-line` **width**, which composites no ink — never from dimming further. The floor moves when the ink or paper tokens move: recompute it, never reuse the number.
- **The week list is a GRID ITEM, so it must carry `min-width: 0` (#3589).** `.fcal-shell` lays the week list out in a `1fr` track, and a grid item's *automatic minimum size* is its **min-content** — which a `FlowFeedItem` row makes large, because `.fc-title` / `.fc-studio` are `white-space: nowrap` and `overflow: hidden` clips at paint time without shrinking min-content. Measured at 390px: the row's min-content is **369px**, the `1fr` track resolved to **380.203px** inside a **334px** shell, and `main.flow-content`'s `overflow-x: auto` turned the excess into a **horizontal drag on mobile** — the whole app is one mobile-width column (`page-canon` §1), so that is always a defect. With `min-width: 0` the track is the shell's width and the title **ellipsises**, which is what the card was always designed to do when space is tight and how the same card behaves in the feed at the same width. **The feed is immune for a structural reason, not by luck:** `.fd` is a flex item of a *column* flex parent, where the automatic minimum applies to the vertical axis and the width is stretched — the bug needs a grid track. Month mode and the day panel were measured in the same run and neither overflows (the panel is a full-width fixed sheet, not a track-constrained item). Guarded live by `claims.js` `no-surface-scrolls-horizontally`.
- **Fallback without scroll-driven animation (#3316).** A browser without `animation-timeline: view()` support (or `prefers-reduced-motion`) cannot run the opacity fade above — since #2382 dropped rotateX/scale, that opacity ladder is the ONLY depth cue, so disabling the animation used to disable focus entirely (every row rendered identically, contradicting the same «зараз» law this fallback exists to preserve *without motion*). The row nearest «зараз» is now marked in markup (`data-fcal-week-now`, computed the same "nearest either side of now" rule as the feed's own `data-fd-now`), and the fallback CSS uses it to keep exactly one row lit while the rest recede statically — the fallback drops the motion, not the law.

## Composition

- **Composes:** `FlowFeedItem` (drill-in feed / week rows), `FlowIcon` squircle type-icons (mini-menu), `FlowSegmented` (Week/Month toggle).
- **Composed by:** `/calendar` (consumer) + `/practitioner/calendar` (host) shells — each wraps it in `FlowMasterDetail` + `EventDetail` (#2245); the recurrence picker (§4a).

## Discrepancies / backlog

- ~~`FlowMonthGrid` (month) + `FlowCalendarGrid` (week) are two components today → merge to `FlowCalendar` + `Mode`.~~ **Resolved (#1958):** single `FlowCalendar<TItem>` with a `Mode` parameter; both legacy components deleted, both consumers (`/calendar`, `/discover`) migrated.
- ~~Confirm the day-cell event-line colour tokens exist per feed-type (`--take`/`--ouchre`/`--el`/`--ai`).~~ **Resolved (#1958, extended):** the tokens exist (`--take`/`--ouchre`/`--ai`) **and** the contract now carries the feed-type discriminator. `IFeedItem.Kind` (enum `FeedItemKind`: `Schedule`/`Payment`/`Student`/`Content`/`Membership`/`Other`) is set by every adapter, and the month-grid lines colour **per feed-type**: schedule→`--take`, payment→`--ouchre`, students→`--ai`. §5 dictates a type colour only for those three; other kinds keep the discipline element accent (`--wood/--fire/--earth/--metal/--water`, falling back to `--take`).
