# Calendar home (`/calendar`) — page spec

> **D13 (DEC-207, owner 2026-10-12):** from 768 the views are Список · Тиждень · Місяць, default Тиждень; on a phone Тиждень · Місяць (the week is the list). «Роль» (Викладаю · Мій простір · Відвідую) is a filter category. See page-canon §4.

## Redesign by the boards (owner 2026-10-21, 15:00 — P1, #8201)

**The boards are the only visual source** (`board-index.md`: `DeskCalMonth`, `DeskCalWeek` for 1440 px; `CalendarMonth`, `Calendar` for a phone; `FeedFan` / `FeedCard` for the filter on a phone; `SwipeDays`; the shell rail `DeskCalMonth` draws is #7657, not this page). Where a section below describes something the boards do not draw — the TYPE-SPINES plates, the day panel, the «Фільтр подій» tags and the «Завершені / Закриті» chips, the source chips — **this section wins**. An element absent from the boards is not built (rule of 2026-10-21): the list at the end names each such place, one `нет доски` line per place, in the chat.

### ≥ 768 px — `DeskCalMonth`, `DeskCalWeek`

| Zone | The board draws | Today (staging) |
|---|---|---|
| Header, left | the title in Cormorant: «Жовтень 2026» (week: «Жовтень · 12–18»), round «‹ ›», the pill «Сьогодні» | a tonal bar: a small «Жовтень 2026» in the middle, the arrows at the edges |
| Header, right | an underlined segment **«Список · Тиждень · Місяць»**, default **Тиждень** (D13, DEC-207) | «Тиждень · Місяць» |
| Under the header | one **`FlowFilter` row**: «Пошук · Роль · усі · Статус · Майбутні · Формат · Дисципліна» (D13-A5) — the same component as the feed's, not a second one | «Фільтр подій» and the chips «Завершені / Закриті» under the grid |
| Right of the filter | the role legend **● викладаю · ■ мій простір · ○ відвідую** (the role is a filter category; the legend is its key) | none |
| Month cell | up to **3** lines «● 18:30 Pilates для спини» — a dot by role, the time, the title — then **«+N ще»**; today = a green disc on the number and a tinted cell; past days muted; weekend names red (§ below) | filled plates «Хатха-йога · демо» without a time |
| Week | a time grid 07:00–21:00, day columns «пн 12 … нд 18»; an event is a block with the time, the title and **one state word**: «відмітьте» · «6 присутні» · «пауза» · «1/12» · «4/10» · «Повно» · «записано» · «перенос» | the week list of cards |
| Right panel | **none** — selecting an event opens its sheet (`EventDetail` in `FlowMasterDetail`) as before | a day panel «21 жовтня» with «Додати подію» |
| Create | **not drawn** — see `нет доски` 1 | «Додати подію» in the day panel |
| Shell | the rail on the left (#7657) and no dock on a desktop; no role chip and no search in the header where the filter stands (D13-F3) | the header with the role chip and search, the dock at the bottom |

### Phone — `CalendarMonth`, `Calendar`

- Header: the title «Жовтень 2026» on the left, the segment **«Тиждень · Місяць»** on the right.
- Month grid: the numbers with **dots under the date by role** (● / ○), **no plates**. The week view is the strip of the seven days with their numbers.
- **Four states of a day number (owner 2026-10-22, 1.2; board `CalendarMonth`):** a past day is dimmed; **today** = the green number in a thin green ring, no fill; the **selected** day = filled with the text colour, the number in the paper colour; **today selected** = the green fill; the keyboard focus is its own 2 px outline and is never the selected style. The days of the neighbouring months are muted and cannot be selected. A tap on a day selects it (1.3) — the selection is never undone by a second tap.
- Under the grid, **one day — the selected one** (1.1; today by default when it is on screen, the first of the month otherwise): its header «Сьогодні · пн, 12 жовтня» / «Завтра · вт, 13 жовтня» / «Четвер · 15 жовтня», then the rows — each row is the D13 class row (`FlowClassRow`: time · title · fill «1/12» or a status «завершено» / «записано», the teacher's name and avatar for a class of someone else).
- **A day with no classes** (board `CalendarMonthEmpty`, «день без занять»): «18 жовтня занять немає» / «Оберіть інший день або створіть заняття.» and «+ Заняття на 18 жовтня» (the event form on that date) — the button only for whoever may create and only for a day that is not before today (a class cannot start in the past); for anyone else the hint is «Оберіть інший день.» and there is no button. There is no «empty month» state any more: a month with no classes is an empty selected day.
- **The phone week (owner 2026-10-22, 1.5–1.6; boards `Calendar`, `CalendarWeekEmpty`, `CalendarWeekLoading`, `CalendarWeekError`):** inside a day the rows are separated by spacing only — the one rule is under the day header, a row draws no line of its own. The strip of the seven days stays in all three states (without dots while loading or failed). **Empty:** «На цьому тижні занять немає» / «Перейдіть до іншого тижня або створіть заняття.» and «+ Заняття» (the event form on the first day of the week a class can still start on) — the button only for whoever may create and not for a week wholly in the past (the hint is then «Перейдіть до іншого тижня.»); the list of seven empty day headers is not drawn. **Loading:** two day groups of skeleton — a short header bar and the rule, then two rows and three rows of two bars. **Error:** «Не вдалося завантажити календар» / «Перевірте з’єднання і спробуйте ще раз.» / «Спробувати ще» (reloads). The desktop week keeps its own states.
- The filter is the **FAB at the right above the dock** (D13-F1, `FeedFan` → the category card); it is `FlowFilter`'s phone half, already built (#8182).

### What `FlowFilter` brings and what it does not yet (QA, #8191/#8182)

One component, `Components/Shared/FlowFilter.razor`; ≥768 it draws the row of pills with a popover each and «Скинути», a phone the FAB, the fan and the card. The calendar passes its own categories: **Пошук** and **Дисципліна** can be filled today; **Роль** (викладаю / мій простір / відвідую), **Статус**, **Формат** and **Зал** need data the rows do not carry (no role on a row, no hall id, no glyph for the format) — those are #8163 (calendar projections, P2) and they arrive pill by pill, **not as dead pills**.

### Slices (each one flagged, default-off where unfinished; each PR carries the board file and 390/1440 shots beside it)

1. **C1 — header and segment** (≥768): the Cormorant title, the round arrows, «Сьогодні», the segment «Список · Тиждень · Місяць»; the tonal bar leaves. **Built (#8201 C1, #8205):** the title (month «Жовтень 2026», week «Жовтень · 12–18») in **Cormorant 24px** (D13-R7; the family is now self-hosted — `--display`, Cyrillic and Latin, the first step of F-36), the round «‹ ›», the pill «Сьогодні» and the segment on the right, from 768 px by CSS (below it the quiet period line and the edge arrows stay, as `CalendarMonth` draws no arrows). The segment has **two** items until C5 — **«Список» comes with C5**; a pill without a view behind it would be dead.
2. **C2 — the filter row**: `FlowFilter` in the calendar with the categories that have data; «Фільтр подій» and «Завершені / Закриті» leave. **«Статус» built (#8201 C2f, board `DeskCalStatus`, owner 2026-10-21):** «Майбутні · Завершені · Скасовані», several at once, default «Майбутні» (nothing picked) — so by default a class that has ended or been cancelled is not drawn until «Завершені» / «Скасовані» is picked; adding one keeps «Майбутні», and returning to «Майбутні» alone is no narrowing. Always offered (it is a property of every event); not applied in range-pick. The board draws «Скасовані» where the older spec line said «Закриті»; the board wins.

   Пока `Release.Calendar.PhoneBoards` выключен, старый телефонный экран (< 768) не применяет «Статус»: фильтра на нём нет. Десктоп применяет всегда. Исключение и чтение ширины удаляются вместе с флагом (the one predicate is `FlowCalendar.OldPhoneScreen`; the width is told by `flow-calendar.js` on attach and on every crossing of 768 px).
3. **C3 — the month cell** (≥768): «● 18:30 Title» lines, max 3, «+N ще», today / past; the plates, the type-spines and the day panel leave.
4. **C4 — the week grid** (≥768): the time grid with the state words.
5. **C5 — «Список»** (≥768): the list view the segment names (rows of the D13 class row, by day).
6. **C6 — the phone**: dots under the date, the by-day list of `FlowClassRow`, the header and the segment.
7. **C7 — data** for the missing categories (#8163).

### Requests and drafts of the author (board `MyRequestsCalendar`, data #8265, view #8266)

`GetMyHostingRequestsHandler` is the one reader: the author's pending `SlotHostingRequest`s, their unsent drafts with a date, and their drafts without one — apart, each with `UpdatedAt` for «збережено <date>». The group «Без дати» is ordered by `UpdatedAt`, newest first (owner 2026-10-22). Which grid day an undated draft touches is the view's call. Only the author sees any of it: a draft has no tenant, so the reader keys on the actor alone.

### `нет доски` — said once, here and in the chat

1. **Creating a class from the calendar on a desktop** — `DeskCalMonth` draws no create button (the old day panel carried «Додати подію»). Until a board says where it lives, the calendar has none on ≥768; the create entry stays where the boards put it (the rail's «Меню» / «Актуальне»).
2. **The «Список» view** on ≥768 — the segment names it, no board draws it. Built last, behind the others, or after a board.
3. **The week grid's empty hours and the event overflow in a narrow column** — `DeskCalWeek` draws a full week only.
4. **The phone's loading / error states of the MONTH** — the empty day and the week's three states are drawn (`CalendarMonthEmpty`, `CalendarWeek*`).
5. **The marks of a source** (a followed teacher / studio — the chips «Викладач» / «Студія» of §Event sources) — the boards draw the role legend, not the source; the chip is `FlowClassRow`'s (S1c) and is kept on the phone list only.


| field | value |
|---|---|
| **Route** | `/calendar` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/CalendarPage.razor` |
| **Layout** | MainLayout (root `_Imports.razor`, no override) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — **SHELL-tier**: `FacetRoutes.Home` maps the Host facet here (`Host → /calendar`), and page-canon §4/§6 name Календар as "the desktop" — one of the three dock destinations on a phone (**Актуальне · Календар · Меню**, D46 — the profile and «Вхідні» live in the header; on a desktop the rail replaces the dock, #7657). Heavier canon obligations than an ordinary page: the month-grid rules of component-canon §5, the layout law of page-canon §2, and the dock destination binding of §1 all apply here. |
| **Board** | `canvas/Calendar.html`, `canvas/CalendarMonth.html`, `canvas/RoleFilter.html`, `canvas/DeskCalWeek.html`, `canvas/DeskCalMonth.html`, `canvas/FeedFan.html`, `canvas/SwipeDays.html`, `canvas/SwipeMap.html`, `canvas/SwipeTeachers.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 · TRC-CALENDAR-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Календар** dock destination — "the desktop with links" (page-canon §4): a month grid where each day carries type-spines, drilled in steps (date → the day's classes as feed rows → selecting a class opens its **EventDetail**, #2245). This page is a thin host: it resolves the caller's actor identity, hands a `LoadItems` delegate to the shared `FlowCalendar` component (which owns grid rendering, the day-panel, and per-item states — component-canon §5), and wraps it in a `FlowMasterDetail` (`Sheet="true"`) whose `Detail` slot renders `EventDetail` on the selected slot — the same item-open pattern as `pages/me/feed`.

## Parity — the calendar is the grid projection of the feed (#2906)

**Календар is not a third archetype. It is one of two projections of the same data.** Стрічка and Календар read from the **same `IActiveFeedStore`** (the feed's `GetAggregateLoader`), open the **same `EventDetail`** in the **same `FlowMasterDetail`**, and the feed's «в календар» terminus flows **into** this grid. The feed is the «зараз» axis (linear); the calendar is the month grid. **Same data source, two projections** — so a fix to the feed's data, states, or vocabulary is mirrored here rather than diverging. Concretely, the parity rule binds:

- **Data source.** The grid loads `FeedStore.GetAggregateLoader(actor, tenant, roles)` — the events of the facet the actor is wearing, never a calendar-private query. **Each role sees its OWN projection (owner ruling 2026-10-08, #7193):** Student — own bookings ∪ tracked (followed) open slots; Teacher — only the classes the account teaches; Host — only the studio events it hosts. A Teacher or Host calendar shows NO student-role event: not the account's own bookings in other teachers' or studios' classes, and not the events of the teachers and studios it follows. This supersedes the earlier «one grid across all three facets» reading (the #7143 union of student bookings into the Teacher/Host calendar is removed). Since **#5943 (owner ruling 2026-09-20)** the calendar ALSO shows the student's tracked (followed) OPEN slots — the reverse of the earlier «own-commitments rule», which stripped them in `AggregateAsync` via `ShouldStripTrackedContent` (removed). Reason: a student follows a teacher or studio to plan around their schedule, and a calendar that showed only what is already booked cannot help decide *when to book* (§4 «the planning desktop»). **A tracked class must not read as a commitment:** in Week-mode's `FlowCard` row the booked row carries «Заброньовано» text label (`Item.BookingId`), the tracked row does not — text presence, never colour alone (component-canon §9), and it survives the depth ladder because it is a label, not a tint. **Month-mode's `CalendarDayRow` (#6495) drops this label from the row entirely** (owner-confirmed): the distinction is one tap away in `EventDetail`'s own booking-state block instead. **The allowlist is unchanged** — `IsCalendarEventRole` still admits only the three event groups, so a followed PERSON never reaches the grid (#2937, «event not found»); every tracked row is a real slot with a slot id. Guarded by `DefaultActiveFeedStoreMergeTests`.
- **Item-open pattern.** A day-panel row is [`CalendarDayRow`](../../components/CalendarDayRow/spec.md) in Month-mode, `FlowCard` in Week-mode (§6, #6495 — see *Component inventory*); selecting either opens `EventDetail` in the `FlowMasterDetail` `Detail` slot — identical to `pages/me/feed`. **Identical includes the exceptions:** a trust-closing row («Чи змінила ця подія вашу довіру?», `TrustReflectionFeedItem`, #2601) is an ACT, not a slot, and opens the closing form `/me/close/{OccurrenceId}` exactly as `FeedPage.OpenItem` does. Handing its id to `EventDetail` asked for a slot that does not exist and showed «event not found» on prod (#6369). Guarded by `CalendarPageTests.Calendar_TrustClosingRow_OpensTheClosingForm_NotEventDetail`.
- **Student session proposal (#6667).** A student's day-panel carries a second assist row, «Запропонувати заняття», beside «Знайти заняття»: the same `RequestSessionInterestCommand` a practitioner card sends (#6292), pre-dated to the selected cell — a signal, never a `ScheduleSlot`. This page supplies the step (`CalendarSessionProposal`, through `FlowCalendar.ProposeStep`) only for the student facet; details in [`FlowCalendar` → Student proposes a session](../../components/FlowCalendar/spec.md).
- **State contracts.** The «no context» dead-end is a `FlowEmptyState` (#2900), the **same** primitive and message (`Feed.NoContext`) the feed uses for the same state — not a calendar-local string over a void. The day-panel's role-specific create-trigger is a shared **`AssistRow`** (#2906) — the very component the feed's create-menu uses — so «Створити заняття»/«Знайти заняття» read in one vocabulary with the feed, not a calendar-local copy.

This section is the source of truth for the parity rule: when the feed's order, empty/error, «зараз» semantics, or create-trigger vocabulary change, mirror them here.

## Event sources — colour-coded, and a student can hide the followed ones (#6962)

> **Superseded on the desktop by *Redesign by the boards*:** the boards draw the role legend (● викладаю · ■ мій простір · ○ відвідую) and the `FlowFilter` row; the «Фільтр подій» tags, the source spines and the plates below are removed in slices C2/C3. What is kept: the rule that followed events never appear in a teacher's or host's calendar, and the chips on the phone list.

Since #5943 the grid mixes three kinds of event, and a student cannot tell whose class a cell is. Owner rulings (2026-10-08, on #6962): **three sources**, **everything shown by default and remembered on the device**, **the toggle is for students only**.

| Source | Meaning | Spine (Month cell) | Row word | Hideable |
|---|---|---|---|---|
| `Own` | the viewer's own booking, or a class the viewer teaches/hosts | solid, `--take` (unchanged) | none — no chip (#7226) | never |
| `FollowedTeacher` | an open slot of a teacher the student follows | solid, `--sakura` (pink) | chip «Викладач» | yes |
| `FollowedStudio` | an open slot of a studio the student follows | solid, `--wave` (blue) | chip «Студія» | yes |

- **Not colour alone (component-canon §9).** **Every indicator is a solid fill (#7180, owner 2026-10-08) — dashed and dotted spines are retired; a dashed treatment is reserved for drafts, which do not reach the calendar today.** The spine carries colour (and the #6767 individual-session short length); the non-colour cue on the row is the **word inside the chip**.
- **The row marks its source with a chip, not a coloured shape (#7226, owner 2026-10-09: «убрать неканоничные индикаторы цвета ... разместить небольшие бейджи (чипы) в верхнем правом углу»).** The ● ◆ ■ shapes that #6962 drew beside the word are retired. A followed event's row carries a compact, non-interactive chip with the source word, «Викладач» or «Студія», a soft tonal plane of the category colour (`color-mix` ~24% of `--sakura` / `--wave`), `--sumi` text, pill radius, no border. It is 18px tall with 11px text because it labels a row and is not a control. The owner asked for the chip and its corner; **the tint is a proposal pending the owner's word** (open question — see `FlowFeedItem/spec.md` → *The right column's order*). **An `Own` row carries no chip**: own is the default look, so only the exception is marked.
- **Where the chip sits.** At the **top of the row's right column** — the row's top-right corner — above the time. `CalendarDayRow` (Month day-panel): first in `cdr-side`, then the time, then the #6767 type word. `FlowCard` (Week): first in `fc-right`, above the status and time; the «Заброньовано» label stays where it is (#5943). `EventDetail` is unchanged.
- **`Own` is the default**, so a teacher or host with no follows sees no change: no marker, no legend, no toggle. A teacher's own classes and a host's studio events are `Own` in their own role's calendar. **Followed events never appear in a Teacher or Host calendar** (owner ruling 2026-10-08, #7193 — each role sees its own projection; this settles the question #6962 left open), so the source chip is the Consumer facet's alone, and `FlowCalendar` drops any non-`Own` item when `Role=Creator` as a second line of defence behind the loader.
- **The «Фільтр подій» block is gone (owner 2026-10-22, #8304).** The fieldset of tags («Викладачі» · «Студії» · «Завершені» · «Закриті») under the grid is deleted on the desktop and on the phone: no board draws it. Its role — showing and hiding what a student follows — passes to the filter value **«Роль · Стежу»** (22m, built with the 22k relation model), and **until that exists a student simply has no such narrowing: no temporary replacement.** **Followed classes are not in the calendar at all (owner 2026-10-22, #8308): отслеживаемые — только через «Стежу» (22m, #8294); a student's calendar is their own relations to classes — bookings, the queue, what they lead or own — so one who follows and booked nothing has an empty calendar. There is nothing to narrow, which is why there is no filter, not because everything is shown.** The chip and the spine of a followed class stay in the code for «Стежу» to use. The choice a student stored earlier (`localStorage` `flowos-calendar-sources`, a cookie of the same name) is no longer read, and the key is left in the browser unused.
- **Filter, not query.** The data is already loaded; hiding is a client-side filter over `LoadItems`' result. **The allowlist is unchanged** — `IsCalendarEventRole` still admits only the three event groups, a followed PERSON never reaches the grid (#2937), `DefaultActiveFeedStoreMergeTests` stays green. A tracked slot the student has booked becomes `Own` (it is a commitment now), exactly as the booked badge already treats it.
- **Where the source is stamped.** `DefaultActiveFeedStore.ActualAsync` — the one place that knows which leg a tracked row came from (followed teachers → `FollowedTeacher`, followed studios → `FollowedStudio`, the actor-follow leg → `FollowedTeacher`). The component never infers it.

### Day marks — past and weekend (#7180)

- **Past.** An event whose `EndUtc` is before now draws a muted spine (`fcal-line--past`, tone only — colour and source word stay) in the Month cell. Week rows already carry the §6c past-mark.
- **Weekend.** Saturday and Sunday are marked **only by their day names** — Month: the column headers над the grid; Week: the day-name label (`fcal-week-day--weekend`) — painted red (`--rose-ink`, the AA-safe text twin). **The cells are NOT filled or tinted** (owner, 2026-10-08, said twice). No legend entry, no filter.

### Text in the indicator — a device setting (#7228)

The Month cell can carry the class title inside its indicator, switched in **Налаштування → Вигляд → «Текст у календарі»** (off by default; per device, never the account). This page passes nothing: `FlowCalendar` reads the device setting itself, and Week is unaffected. Rules, caps and the contrast requirement (the mobile handle/expanded position was removed by #7280 — the grid fills the area instead; the day sheet scrolls only when raised): [`FlowCalendar` → Text in the day-cell indicator](../../components/FlowCalendar/spec.md).

## Component inventory

`FlowCalendar<TItem>` (generic over `IEventFeedItem`) — the consolidated calendar (component-canon §5: rounded day cells, fixed-position day number, up to 5 stacked type-spines + `+N` overflow, today/active-date tone lift; date → day-panel → class-select drill-in). The day-panel (Month-mode) lists that day's classes as [`CalendarDayRow`](../../components/CalendarDayRow/spec.md) rows (component-canon §6: trimmed person-focus — photo+name primary, hall+discipline secondary, `HH:mm` time — no depth ladder, #6495) plus a **role-specific assist row** — teacher/host: «Створити заняття»; student: «Знайти заняття» + «Запропонувати заняття» (#6667). Week-mode's list keeps `FlowCard` (component-canon §6a-floor's shared `fcal-depth` ladder), unchanged by #6495 — rendered `BeltManaged` like the feed (#6625): the drum's own scroll timeline owns depth and the single «зараз» focus, so no card carries `fc-focus`/`fc-depth-*` of its own (every row used to read as active), and a class that has ended wears the §6c past-mark. Guarded by `FlowCalendarTests.Week_Cards_AreBeltManaged_AndAnEndedClassIsMarkedPast`. Selecting a class raises `OnItemSelected`; this page holds the selected slot id and renders `EventDetail` in the `FlowMasterDetail` `Detail` slot (#2245).

**#2564 — the `cal-top`/`cal-nav-link` pill to `/practitioner/venues` is retired.** The calendar is where a class is placed in time; it is not where a place is described (name, capacity, equipment, welcomed disciplines) — that category error is what put hall authoring here in the first place, back when a studio could exist with no space at all and the calendar was the only room with a door (#2534/#2603 closed that hole: every studio is provisioned with a default space now). Space management is reachable from the Settings ring's **«Простори»** category (page-canon §5a) and from the host onboarding wizard's own first-space step (`docs/ui/pages/onboarding/host/spec.md`) instead. The calendar keeps only the hall **lane** — a class's placement in a space, a *use* of it, never its authoring — once that lane view is built (currently unimplemented; `HostCalendarClient.GetCalendarAsync`'s lane shape exists in the Web client but nothing renders it yet). Until then the calendar's master-detail wrapper and the "no context" fallback are the only markup — no hall-related affordance of any kind.

## Behaviour

- Resolves the caller's `PlatformActorId` from the `FlowClaimTypes.PlatformActorId` claim on `OnParametersSetAsync`.
- If resolved: renders `FlowCalendar` (inside a `FlowMasterDetail`) with `LoadItems="FeedStore.GetAggregateLoader(...)"` (the same `IActiveFeedStore` the Стрічка tabs use), a `Role` resolved from the actor's claims (Creator for teacher/host, else Consumer), and a localized empty message (`Calendar.Empty`).
- Selecting a class (`OnItemSelected`) sets `_selectedSlot`; the `Detail` slot renders `<EventDetail SlotId=... OnClose=... OnBookingChanged=... />`. Closing (swipe-down or scrim tap, component-canon §4d) clears the selection. Selecting a trust-closing row navigates to `/me/close/{OccurrenceId}` instead (#6369, see *Parity*).
- If unresolved (claim missing after the auth check has already passed): shows a **`FlowEmptyState`** (icon + `Feed.NoContext` message, #2900) instead of the grid — the same no-context primitive the feed uses (see *Parity* above), not a lone string over a void.
- All data loading, month navigation, the day-panel, and drill-in interaction is owned by `FlowCalendar` — this page has no loading/error handling of its own beyond the identity-resolution branch above and the selected-slot state.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading / background refresh / empty / partial failure | **Delegated to `FlowCalendar`** — this page does not implement any of these itself; see `FlowCalendar`'s [spec](../../components/FlowCalendar/spec.md) + component-canon §5 contract. The event-detail states (loading/error/not-found) belong to [`EventDetail`](../../components/EventDetail/spec.md). |
| unauthorized (401) | Handled upstream by the base `[Authorize]` attribute (redirect to sign-in) — never reaches this page's code. |
| identity claim missing (`_actorId is null`) | Plain text `Feed.NoContext` message, no grid rendered. **Not** the same as unauthorized (auth already succeeded) — see Discrepancies. |

## Discrepancies / backlog

- The "no context" state (`_actorId is null && _initialized`) reads like a degraded/edge condition (an authenticated session whose `PlatformActorId` claim didn't resolve), not a normal product state — it has no retry action and no explanation of what went wrong or what to do next, unlike the `partial failure` states this facet's list pages (`/me/bookings`, `/me/history`) at least surface with a retry button. Worth deciding whether this should redirect to re-authentication, show a support contact (page-canon §8's "tenant missing/suspended" pattern), or is truly unreachable in practice.
- This page carries none of `FlowCalendar`'s own states in its markup — the loading/empty/error behaviour a user sees here is documented in that component's [spec](../../components/FlowCalendar/spec.md).
