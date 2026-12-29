# FlowCalendar — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowCalendar` *(week/month modes)* |
| **Supersedes** | `FlowMonthGrid` + `FlowCalendarGrid` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §5 — Calendar · §4a (Тиждень/Місяць) · TRC-CALENDAR-001 |
| **Vocabulary** | Calendar |
| **Board** | `canvas/DatePhone.html`, `canvas/DateTimeDesk.html`, `canvas/PickerRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `../../pages/calendar/mockup.html` *(ratified 2026-07-07; supersedes the retired `15-calendar` reference mockup)* |
| **Status** | **spec-done** — built (#1958): `FlowCalendar.razor` consolidates month grid + week feed-barrel; `FlowMonthGrid`/`FlowCalendarGrid` retired. Header = ‹ FlowSegmented(Тиждень\|Місяць) ›, quiet selected-date line, no panels |

The calendar — **month grid** and **week** views in one component (§4a: "Тиждень = feed-barrel day list; Місяць = the `FlowCalendar` grid — same data, two representations"). Consolidates `FlowMonthGrid` + `FlowCalendarGrid`.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Mode` | `CalendarMode` | `Month` | `Month` (grid) / `Week` (feed-barrel day list). |
| `LoadItems` | `Func<DateTimeOffset,DateTimeOffset,Task<IReadOnlyList<TItem>>>` | — | **EditorRequired.** Window loader. |
| `OnDateClick` | `EventCallback<DateOnly>` | — | Month: a date was picked (below 768 px the list under the grid shows that day's classes). |
| `OnItemSelected` | `EventCallback<TItem>` | — | A **class** was selected (a row of the week or of the picked day, a cell row from 768 px) → the host opens **EventDetail**. |
| `OnDaySelected` | `EventCallback` | — | Month: a day became the picked one (also the default today-focus) → the host closes an open EventDetail of the previous day (#3302). |
| `EmptyMessage` | `string` | "" | Quiet empty note in Week only, rendered **only when the host passes one** — there is no fallback text. An empty Month shows the bare grid and no note (#7180). `/calendar` passes none: the owner removed the calendar's empty captions (#7226, 2026-10-09), so an empty week is just the seven-day grid below (#7280). |
| `Role` | `CalendarRole` | `Consumer` | `Creator` (teacher/host) gets the create keys: the header's «+ Заняття» (today) and the «+» of the picked day (`CreateHref?date=`, default `/admin/schedule/new`; a viewer with no tenant passes `/practitioner/events/new`, #6551), **none on a past day** (#3234, #3351). The event type is chosen inside the form (#3304). `Consumer` (student) gets no create key. |
| `SeekRequestHref` | `string?` | null | #13128 — a student's request key: when set and `Role` is `Consumer`, `PageActionList()` returns one action «Залишити запит» (head label «Запит», search icon; D52-X108) that goes to this address, so it stands in the dock «Дії» below 1024 px and as the round head key left of the Тиждень · Місяць switch from there, in the week and the month alike (`fcal-shell--seek-key`). The calendar draws no request link of its own; the host decides the address and what opens. |

`@typeparam TItem : IEventFeedItem`.

A create key opens the target form with the day's date **already fixed** — see `CreateSlotPage`'s time-only picker note in `../../pages/calendar/spec.md` (or the create-slot page's own spec if one exists) for how the Start/End fields respond to that context (time-only, not a full date+time re-pick).

**Selecting a class opens EventDetail, not a typed feed (ratified, smith 2026-07-08, #2245 — supersedes the "type-menu → typed feed of the day" drill this spec used to describe).** In both representations the terminal click is a **single class**, and it opens the [`EventDetail`](../EventDetail/spec.md) panel (Title · price · booking CTA) — the host wraps `FlowCalendar` in a `FlowMasterDetail` (`Sheet="true"`) and renders `EventDetail` in its `Detail` slot on `OnItemSelected`, exactly as `pages/me/feed` does. FlowCalendar itself is generic (`TItem`) and never references EventDetail — it only raises the selected item.

## Header controls

Header = **`‹ [Тиждень | Місяць] ›`** — the **Week/Month toggle in the centre**, **paging arrows at the far edges**. The arrows page the period **by month or week per the selected mode**; the toggle switches representation (active = **take colour only, no underline** — the shared `FlowSegmented` default underline is suppressed and the active label tinted instead; vertical divider between the two). **Above** the toggle sits a quiet line naming the **period — the month name + year** (e.g. «Липень 2026», per the ratified mockup; repositioned above the toggle 2026-07-08 at owner request), *not* just the year and *not* a "Today" label; the selected day's full date reads in the day-detail inspector, not repeated as a header line (#2068). Grouped by alignment — no filled plate/pill; tone + lines only. Cells carry no fill — only the **selected date** is a raised tone.

## Behaviour — Month grid (§5)

- **Rounded day cells separated by a gap** (not a hairline table grid).
- **Swipe pages the month (#6492).** On touch, a horizontal swipe on the grid moves one month — left = next, right = previous — the same step as the ‹ › arrows, which stay (a swipe is never the only route). A page turn is ≥ 50px of horizontal travel that dominates vertical by 1.5×, so a scroll never turns the month; a tap is untouched (day-cell tap-to-open and the Тиждень/Місяць toggle behave as before). Only a gesture that STARTS on the grid counts — the list under the grid and the Week list are not swipe surfaces — and touch only (`js/flow-calendar.js`, attached to the shell; one circuit call per swipe, never per move). The grid carries `touch-action: pan-y` so the browser does not claim the horizontal drag.
- **Day number fixed at the top** of every cell — identical baseline across the row (numbers never shift when event counts differ).
- Below it, **event lines stack vertically**, one per event, **coloured per feed-type** via `IFeedItem.Kind` — schedule `--take` · payment `--ouchre` · students `--ai`; other kinds fall back to the discipline element accent — **up to 5**; remainder → a small **`+N`**.
- **Today = take number**; the **active date is lifted by tone** (raised tonal plane `--paper-2`/`--sel`), **never a border or shadow**.
- **Which month the grid shows, which day is "today", and the period label are all STUDIO time — never the server's UTC (#4860).** Stated here because it is a *behavioural* contract that looks like an implementation detail and was broken twice. Kyiv is UTC+2/+3, so between UTC midnight and studio midnight the two disagree about the DATE, and on the 1st of a month they disagree about the MONTH. #3546 moved the today-cell and the week window to studio time; the month **anchor** kept reading `DateTime.UtcNow` until #4860, so for three hours on the 1st the grid rendered the previous month — period label included — with today sitting in it as an out-of-month trailing cell, nothing selected, and the month *query* fetching the wrong window too. The symptom reads as "the calendar is broken", never as "the month is off by one", which is why it survived a month at a time. `StudioTime` is the single source for all three, and it now takes an injectable `TimeProvider` so this is testable on any day rather than only during the window it breaks.
- **The picked day (#13422).** A tap picks a day: from 768 px the cell is marked (`fcal-cell--selected`) and the day's classes are the cell's rows and the «+N» popover; below 768 px the list under the grid shows that day's classes as [`CalendarDayRow`](../CalendarDayRow/spec.md) rows. Today is picked on load (#1779). Selecting a class raises `OnItemSelected` and drops the pick → the host opens **EventDetail**. There is no day panel or day sheet: it was hidden at every width from #8201 and is deleted, with its assist rows.
- **The phone week below 768 px is not the belt (#8258).** Below 768 px the week's by-day list draws the one-line class row of the board `Calendar` (`CalendarDayRow` with `PhoneBoard`, spec → *The phone list by the boards*), not a `FlowCard`, so the belt and its hover line below do not apply there; a tap still marks the day in the strip and opens the class.
- **Week rows are belt-managed (#6625).** Each week `FlowCard` renders `BeltManaged="true"`, as in the feed: the belt's scroll timeline owns depth and the single «зараз» focus, so no row carries `fc-focus`/`fc-depth-*` of its own (before, every row read as the lit active one) and a class that has ended wears the component-canon §6c past-mark. Guarded by `FlowCalendarTests.Week_Cards_AreBeltManaged_AndAnEndedClassIsMarkedPast`.
- **Hover lights the row's own line — Week-mode only (#4052, mirrors #4047 on the feed drum).** Each `FlowCard` row in the week belt is the button, so it must answer edge-to-edge — hover is a second trigger for the SAME lit line the drum's own focus row already reaches, not a second line. `.fc-card::after` stays suppressed inside the belt (as it always was), so the trigger sits on `.fcal-week-item::after` via `:has(.fc-card--clickable:hover)`, set to `fcal-line`'s own lit mark (`--take` + `0 0 6px --take-glow`, full opacity) — the belt's **own** values, not the feed's 86%/2px, since this line never was the feed's line (different width, no height swing). **The Month day-panel had the identical pairing on `.fcal-panel-item` until #6495**, which retired that whole ladder along with the FlowCard row it drew (`CalendarDayRow` draws its own simple hover/focus state instead — see that component's spec).
- **That hover is POINTER-ONLY, and the week belt's press is the same line (#4062, component-canon §1a).** The rule above sits inside `@media (hover: hover)`, with an identical `:has(.fc-card--clickable:active)` twin carrying it on touch — `animation: none` is load-bearing in the press exactly as the hover rule's comment explains, for the same cascade reasons. Not a `--key-press` plane: a belt row is a line (§0.3), and `app.css`'s global press covers `button`/`[role=button]` generally but a row's own signal wins. The difference that matters is **when it ends** — `:hover` latches on touch and a calendar row opens its detail in place, so the tapped row would stay lit behind the sheet and after it closed; `:active` is released with the finger.
- **Mobile:** the month grid, then the picked day's list under it (board `CalendarMonth`). The grid **reserves space above the floating dock** (never overlapped, §4a).

## Behaviour — Week

- **An empty week shows its days (#7280, owner 2026-10-11).** A week with no event renders the **seven day headers** — name + date, empty, today lit, weekends in red — exactly as a filled week draws them, instead of a blank page. A filled week keeps hiding the days that have nothing (a quiet day is not a row). The host's `EmptyMessage`, when it passes one, still sits above the grid.

- **Flat** day-grouped list (#2938, owner ruling 2026-07-17): rows fade by **opacity alone** as they leave the scrollport centre — **no perspective / rotateX / scale**. The 3D barrel distorted real content, the same reason the Стрічка feed dropped its own in #2382; Week had kept the retired barrel. A soft top/bottom mask (edge fade) stays. Items selectable → **EventDetail** (via `OnItemSelected`). Same data as Month.
- **The period label («Вересень 2026») is drawn in the active-element colour, `--take-ink` (#6607, owner request via Danylo 2026-09-29)** — the same ink the active «Тиждень/Місяць» segment and today's date number use, so the header reads as one lit group instead of a grey line above a green one. It was `--sumi-3` («quiet period line, tone only»). It stays a label, not a control: no plate, no underline, `pointer-events: none`. `--take-ink` is the text-safe take token, so contrast is the segment's own, in both themes.
- The **header** (period label · Тиждень/Місяць toggle · nav arrows) is **pinned** — it stays put while the week list scrolls beneath it (#2938: the whole top block used to scroll away).
- **The fade floors at `.68`, and the number is derived, not chosen (#3576, component-canon §6a-floor).** Row opacity composites the row's **text**, so the deepest rung is the lowest alpha at which `--sumi` still clears AA 4.5:1 on `--paper` — `.674` light / `.513` dark. `fcal-depth` shipped at `.28`, where a row's ink measures **1.42:1 light / 1.56:1 dark** (measured live on `/calendar`), and both static branches below held the week list at `.5`. **The same keyframe set drove the week list and the day-panel rows until #6495**, which retired the day-panel's ladder entirely (`CalendarDayRow` is a bounded single-day list, not a belt) — `fcal-depth`/`fcal-line` now govern the week list only. When the depth cue needs more separation than `.68→1` gives, it comes from the `fcal-line` **width**, which composites no ink — never from dimming further. The floor moves when the ink or paper tokens move: recompute it, never reuse the number.
- **The week list is a GRID ITEM, so it must carry `min-width: 0` (#3589).** `.fcal-shell` lays the week list out in a `1fr` track, and a grid item's *automatic minimum size* is its **min-content** — which a `FlowFeedItem` row makes large, because `.fc-title` / `.fc-studio` are `white-space: nowrap` and `overflow: hidden` clips at paint time without shrinking min-content. Measured at 390px: the row's min-content is **369px**, the `1fr` track resolved to **380.203px** inside a **334px** shell, and `main.flow-content`'s `overflow-x: auto` turned the excess into a **horizontal drag on mobile** — the whole app is one mobile-width column (`page-canon` §1), so that is always a defect. With `min-width: 0` the track is the shell's width and the title **ellipsises**, which is what the card was always designed to do when space is tight and how the same card behaves in the feed at the same width. **The feed is immune for a structural reason, not by luck:** `.fd` is a flex item of a *column* flex parent, where the automatic minimum applies to the vertical axis and the width is stretched — the bug needs a grid track. Month mode was measured in the same run and does not overflow. Guarded live by `claims.js` `no-surface-scrolls-horizontally`.
- **Fallback without scroll-driven animation (#3316).** A browser without `animation-timeline: view()` support (or `prefers-reduced-motion`) cannot run the opacity fade above — since #2382 dropped rotateX/scale, that opacity ladder is the ONLY depth cue, so disabling the animation used to disable focus entirely (every row rendered identically, contradicting the same «зараз» law this fallback exists to preserve *without motion*). The row nearest «зараз» is now marked in markup (`data-fcal-week-now`, computed the same "nearest either side of now" rule as the feed's own `data-fd-now`), and the fallback CSS uses it to keep exactly one row lit while the rest recede statically — the fallback drops the motion, not the law.

## An individual session in the calendar (#6767)

`IEventFeedItem.IsIndividual` is read in three places, one per surface the calendar draws; no new component:

- **Month day-cell spine** — a spine is a coloured line whose colour carries the feed *kind*. An individual session's spine is the **same colour and a SHORT dash** (`fcal-line--individual`, 8px wide against the standard 60%/22px) — the **length** is the type channel, so the mark survives to a reader who cannot tell the colours apart (§9: colour is never the only signal). The stack order, the 3-line cap and the «+N» overflow are unchanged.
- **Picked day row (month)** — `CalendarDayRow` gets `TypeLabel="Індивідуальне"` (its spec).
- **Week row** — a `FlowCard`, which draws «Індивідуальне» in place of its capacity block (FlowFeedItem spec → *An individual session has no meter*).

**Mockup:** the pages/calendar mockup carries the short spine; `./mockup.html` the labelled rows.

## The day cell carries no event lines (#10828, owner 2026-11-19)

The month cell's thin event lines («spines») and the device setting that put the class title inside them — «Текст у календарі», #7228 — were deleted: the lines were hidden at every width once the phone calendar became the board's (the dots below 768 px, the desk rows from 768), and the boards of «Вигляд» draw two rows. The key `flowos-calendar-text` is no longer read; a copy left on a device is harmless.

- **The phone header row starts the screen's title at y = 80 (#10114, D52-K6).** The period title is the screen's title: the app header is 68 px and the gap under it is `--screen-top-gap` (12 px), so the title's box top lands on y = 80. The row is centred around the 44 px key, hence its own top padding is 3 px (not 8): the row's top edge sits 5 px above the title. A page adds no room of its own above its title.

### Month fills the available area (#7280, owner 2026-10-11 — supersedes the #7228 handle and expanded position)

The handle under the grid and the two grid positions (normal / expanded) were a compromise experiment (owner); they are **removed** — the handle, `aria-expanded` toggle, swipe-on-handle gesture (`SwipeExpand`), `fcal-shell--expanded` and the `Calendar.HandleExpand`/`HandleCollapse` keys are deleted. The setting «Текст у календарі» stays; its text simply gets more height.

- **The grid takes the whole height** between the header and the dock/filter tags, on every width, text on or off. The month shell is at least as tall as its container, its grid row is the `1fr` one, and a cell's height is **derived** from the area (`grid-auto-rows: minmax(56px, 1fr)` narrow), never fixed. 56px is the floor — a viewport too short for it scrolls as before.
- **Height comes from the device's screen, and is definite.** The shell is `height: 100%` of its container chain (floor 35rem), not `min-height` — a `min-height` left the grid row sized by its tallest cell's content, so on a short phone (360×740) the page scrolled. Measured after: no scroll at 360×640 / 360×740 / 390×844 / 1440×900.
- **A cell holds as many blocks as its own height allows.** On `/calendar` the cell is a size container: content height ≤117px → 3 blocks, ≤94px → 2, ≤70px → 1 (then «+N» for the rest; one label per cap, `fcal-more--t1/t2/tn/tw`). Outside that page the tiers below (narrow 3 / wide 4) stand.
- **Wide (≥768px):** the same fill, with a ceiling (`max-height: 46rem` on the grid) so a 1440px screen's cell never becomes a billboard; beyond it the grid sits at the top of its row.

## Event sources (#6962)

`IEventFeedItem.CalendarSource` (`CalendarEventSource`: `Own` default · `FollowedTeacher` · `FollowedStudio`) is read in four places; the table of colours, patterns and words is in [`pages/calendar/spec.md` → *Event sources*](../../pages/calendar/spec.md).

- **Month cell spine** — `fcal-line--src-teacher` (solid, `--sakura`) / `fcal-line--src-studio` (solid, `--wave`, #7180 — was dashed `--ouchre`, which read as a warning); `Own` keeps the solid kind-coloured line. A line whose event has ended adds `fcal-line--past` (muted); Saturday/Sunday mark only the column header name (`fcal-day-hdr--weekend`, red) — cells are never tinted. Stack order, the 5-line cap and «+N» are unchanged; the cap is applied to what `FlowFilter` leaves.
- **Picked day row (month)** — `CalendarDayRow` gets `SourceLabel` + `Source` (its spec).
- **Week row** — `FlowCard` draws the same word + shape beside «Заброньовано».
- **The «Фільтр подій» tag row is gone (#8304, owner 2026-10-22):** no fieldset, no `fcal-chip`, no hidden-sources state and no `getHidden` / `setHidden` — the filter is `FlowFilter`'s row alone, and what the tags did for followed sources passes to «Роль · Стежу» (22m) when it is built. **Until then the loader hands the student's calendar no followed class at all** (#8308; `DefaultActiveFeedStore.MergeOwnWithBookedTwins` keeps only the twins of what they booked), so `ShowSources` has nothing to mark. See [`pages/calendar/spec.md` → *Event sources*](../../pages/calendar/spec.md).

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `ShowSources` | `bool` | `false` | **#6962** (was `AllowSourceFilter` until #8304, which removed the filter it named). The host opts in to the source mark on a row. `/calendar` passes `true` for the student (Consumer) facet only; creators and `/discover` pass nothing and see no change. |

### A nearby class in the month grid (#13142, board `DeskCalMonthNearby`)

A «поруч» class (#13112) has no role. In the 1440 month grid and the day popover its row keeps the dot column empty (`fcal-ev-dot--nearby`) and its title is muted; the legend of the month adds «без точки — поруч» while such a class is loaded. A row never takes the grey dot, which reads as «організовую».

## Composition

- **Composes:** [`CalendarDayRow`](../CalendarDayRow/spec.md) (rows of the month's picked day, #6495), `FlowFeedItem` (week rows), `FlowSegmented` (Week/Month toggle).
- **Composed by:** `/calendar` (consumer) + `/practitioner/calendar` (host) shells — each wraps it in `FlowMasterDetail` + `EventDetail` (#2245); the recurrence picker (§4a).

## Discrepancies / backlog

- ~~`FlowMonthGrid` (month) + `FlowCalendarGrid` (week) are two components today → merge to `FlowCalendar` + `Mode`.~~ **Resolved (#1958):** single `FlowCalendar<TItem>` with a `Mode` parameter; both legacy components deleted, both consumers (`/calendar`, `/discover`) migrated.
- ~~Confirm the day-cell event-line colour tokens exist per feed-type (`--take`/`--ouchre`/`--el`/`--ai`).~~ **Resolved (#1958, extended):** the tokens exist (`--take`/`--ouchre`/`--ai`) **and** the contract now carries the feed-type discriminator. `IFeedItem.Kind` (enum `FeedItemKind`: `Schedule`/`Payment`/`Student`/`Content`/`Membership`/`Other`) is set by every adapter, and the month-grid lines colour **per feed-type**: schedule→`--take`, payment→`--ouchre`, students→`--ai`. §5 dictates a type colour only for those three; other kinds keep the discipline element accent (`--wood/--fire/--earth/--metal/--water`, falling back to `--take`).


## No session request from the calendar (#12147)

Owner 2026-12-05: the calendar has no «Запропонувати» entry. The two ways in are «Меню → Навчання → Запропонувати» and the teacher's card.

## Range-pick mode (#6843)

A third use of the same grid: **choose a span of days** — the host-lease window (`/practitioner/host-leases/new`). It is the repo's one calendar grid (owner's standing rule 2026-10-02: reuse, no second picker), so the span is a mode of THIS component, not a new one.

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `RangeMode` | `bool` | `false` | Renders the Month grid as a picker: no Тиждень/Місяць toggle, no event lines, no picked-day list. `LoadItems` is still required by the type but is never called. |
| `RangeFrom` / `RangeTo` | `DateOnly?` | `null` | The selected span, **inclusive** of both days; `RangeFromChanged` / `RangeToChanged` fire together through `OnRangeChanged` (`EventCallback<(DateOnly? From, DateOnly? To)>`). |
| `MinDate` / `MaxDate` | `DateOnly?` | `null` | Days outside `[MinDate, MaxDate]` are disabled (`aria-disabled`, not focusable, tap is a no-op). The host passes the studio's today and today + 6 months. |

**Behaviour.** First tap sets the start (`RangeTo` cleared); the second tap sets the end — a day BEFORE the start becomes the new start instead of producing an inverted span; tapping the same day twice is a one-day span (allowed); a tap with both set starts a new span. The span is drawn as a tonal band across the cells (`--take-lo`, ends `--take`), **never a border or shadow** (§5 law). Paging arrows stay; a month whose every day is disabled keeps its shape. Today keeps the take-number mark.

**Why a mode and not a wrapper:** the grid's cell geometry, studio-time «today» (#4860), month paging and swipe (#6492) are exactly what a range picker needs, and a second grid would drift from them the way `FlowMonthGrid`/`FlowCalendarGrid` did before #1958.

## Статус filter (#8201 C2f)

The filter row offers «Статус» — Майбутні · Завершені · Скасовані — with «Майбутні» as the default, so a cancelled class, and a closed past one, is not drawn until it is picked. **D52-X83 (#12708):** the default still draws everything of today, and — for the person who leads (`CalendarRole.Creator`) — any past class that is not closed yet, because «лише майбутні» hid the class that still had to be closed. The row label «завершено · закрити» on such a class waits for its board. Not applied in range-pick. (The old phone screen without a filter, and its exception, were deleted with `Release.Calendar.PhoneBoards`, #10828 layer 6d.) Page spec: `pages/calendar/spec.md` → C2.

## A month that is loading or failed to load (#13409)

Below 768 px: boards `CalendarMonthLoading` / `CalendarMonthError` — the grid stays, the block under it shows six skeleton rows or the message with «Спробувати ще». From 768 px: boards `DeskCalMonthLoading` / `DeskCalMonthError` — the toolbar stays, the cells of the month's own days carry skeleton bars while it loads, and a failure is said above the grid with the same key.
