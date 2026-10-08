# Calendar home (`/calendar`) — page spec

| field | value |
|---|---|
| **Route** | `/calendar` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/CalendarPage.razor` |
| **Layout** | MainLayout (root `_Imports.razor`, no override) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — **SHELL-tier**: `FacetRoutes.Home` maps the Host facet here (`Host → /calendar`), and page-canon §4/§6 name Календар as "the desktop" — the second of the three OS-shell dock destinations (Стрічка · **Календар** · Профіль). Heavier canon obligations than an ordinary page: the month-grid rules of component-canon §5, the layout law of page-canon §2, and the dock destination binding of §1 all apply here. |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 · TRC-CALENDAR-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Календар** dock destination — "the desktop with links" (page-canon §4): a month grid where each day carries type-spines, drilled in steps (date → the day's classes as feed rows → selecting a class opens its **EventDetail**, #2245). This page is a thin host: it resolves the caller's actor identity, hands a `LoadItems` delegate to the shared `FlowCalendar` component (which owns grid rendering, the day-panel, and per-item states — component-canon §5), and wraps it in a `FlowMasterDetail` (`Sheet="true"`) whose `Detail` slot renders `EventDetail` on the selected slot — the same item-open pattern as `pages/me/feed`.

## Parity — the calendar is the grid projection of the feed (#2906)

**Календар is not a third archetype. It is one of two projections of the same data.** Стрічка and Календар read from the **same `IActiveFeedStore`** (the feed's `GetAggregateLoader`), open the **same `EventDetail`** in the **same `FlowMasterDetail`**, and the feed's «в календар» terminus flows **into** this grid. The feed is the «зараз» axis (linear); the calendar is the month grid. **Same data source, two projections** — so a fix to the feed's data, states, or vocabulary is mirrored here rather than diverging. Concretely, the parity rule binds:

- **Data source.** The grid loads `FeedStore.GetAggregateLoader(actor, tenant, roles)` — the actor's OWN events across every facet feed (bookings as a student ∪ classes taught ∪ studio events hosted), never a calendar-private query. Since **#5943 (owner ruling 2026-09-20)** the calendar ALSO shows the student's tracked (followed) OPEN slots — the reverse of the earlier «own-commitments rule», which stripped them in `AggregateAsync` via `ShouldStripTrackedContent` (removed). Reason: a student follows a teacher or studio to plan around their schedule, and a calendar that showed only what is already booked cannot help decide *when to book* (§4 «the planning desktop»). **A tracked class must not read as a commitment:** in Week-mode's `FlowCard` row the booked row carries «Заброньовано» text label (`Item.BookingId`), the tracked row does not — text presence, never colour alone (component-canon §9), and it survives the depth ladder because it is a label, not a tint. **Month-mode's `CalendarDayRow` (#6495) drops this label from the row entirely** (owner-confirmed): the distinction is one tap away in `EventDetail`'s own booking-state block instead. **The allowlist is unchanged** — `IsCalendarEventRole` still admits only the three event groups, so a followed PERSON never reaches the grid (#2937, «event not found»); every tracked row is a real slot with a slot id. Guarded by `DefaultActiveFeedStoreMergeTests`.
- **Item-open pattern.** A day-panel row is [`CalendarDayRow`](../../components/CalendarDayRow/spec.md) in Month-mode, `FlowCard` in Week-mode (§6, #6495 — see *Component inventory*); selecting either opens `EventDetail` in the `FlowMasterDetail` `Detail` slot — identical to `pages/me/feed`. **Identical includes the exceptions:** a trust-closing row («Чи змінила ця подія вашу довіру?», `TrustReflectionFeedItem`, #2601) is an ACT, not a slot, and opens the closing form `/me/close/{OccurrenceId}` exactly as `FeedPage.OpenItem` does. Handing its id to `EventDetail` asked for a slot that does not exist and showed «event not found» on prod (#6369). Guarded by `CalendarPageTests.Calendar_TrustClosingRow_OpensTheClosingForm_NotEventDetail`.
- **Student session proposal (#6667).** A student's day-panel carries a second assist row, «Запропонувати заняття», beside «Знайти заняття»: the same `RequestSessionInterestCommand` a practitioner card sends (#6292), pre-dated to the selected cell — a signal, never a `ScheduleSlot`. This page supplies the step (`CalendarSessionProposal`, through `FlowCalendar.ProposeStep`) only for the student facet; details in [`FlowCalendar` → Student proposes a session](../../components/FlowCalendar/spec.md).
- **State contracts.** The «no context» dead-end is a `FlowEmptyState` (#2900), the **same** primitive and message (`Feed.NoContext`) the feed uses for the same state — not a calendar-local string over a void. The day-panel's role-specific create-trigger is a shared **`AssistRow`** (#2906) — the very component the feed's create-menu uses — so «Створити заняття»/«Знайти заняття» read in one vocabulary with the feed, not a calendar-local copy.

This section is the source of truth for the parity rule: when the feed's order, empty/error, «зараз» semantics, or create-trigger vocabulary change, mirror them here.

## Event sources — colour-coded, and a student can hide the followed ones (#6962)

Since #5943 the grid mixes three kinds of event, and a student cannot tell whose class a cell is. Owner rulings (2026-10-08, on #6962): **three sources**, **everything shown by default and remembered on the device**, **the toggle is for students only**.

| Source | Meaning | Spine (Month cell) | Row word | Hideable |
|---|---|---|---|---|
| `Own` | the viewer's own booking, or a class the viewer teaches/hosts | solid, `--take` (unchanged) | «Моє» | never |
| `FollowedTeacher` | an open slot of a teacher the student follows | solid, `--ai` | «Викладач» | yes |
| `FollowedStudio` | an open slot of a studio the student follows | solid, `--ouchre` | «Студія» | yes |

- **Not colour alone (component-canon §9).** **Every indicator is a solid fill (#7180, owner 2026-10-08) — dashed and dotted spines are retired; a dashed treatment is reserved for drafts, which do not reach the calendar today.** The spine carries colour (and the #6767 individual-session short length); the non-colour cue lives on the row: a *word* plus a small shape (● own, ◆ teacher, ■ studio). The word is `--sumi` neutral text, so it survives the depth ladder (§6a-ink) and AA in both themes; only the shape carries the colour.
- **Where the word shows.** `CalendarDayRow` (Month day-panel): under the time, in the `cdr-side` column, next to the #6767 type word. `FlowCard` (Week): beside the existing «Заброньовано» label, which stays (#5943). `EventDetail` is unchanged.
- **`Own` is the default**, so a teacher or host with no follows sees no change: no marker, no legend, no toggle. A teacher's own classes and their studio's events are both `Own` (the facets are one grid, owner answered «три источника»). **Measured live (#6962):** the aggregate loader merges the Student group for every facet, so a Teacher-facet account that also follows people DOES have followed events in its grid. The owner's ruling «toggle for students only» was given on the opposite premise, so the legend is wired to the Consumer facet only for now and the Teacher/Host case is an open question on the PR — not decided silently.
- **Legend = control.** Since #7180 it sits **under the month grid** (Month) and **under the header** (Week), and renders whenever the calendar is loaded outside range-pick. Source chips — «● Моє» (static) and two toggle chips «◆ Викладачі» / «■ Студії» (`aria-pressed`, 44px hit area) — appear **only when the host opts in and the loaded window contains a followed event**; the two static day marks below always appear. A pressed chip shows that source; un-pressed hides its events from the grid, the day-panel and the Week list alike. In Month the legend costs no header chrome: it is the line under the grid.
- **State.** Default: all shown. Remembered per device (`localStorage` key `flowos-calendar-sources`, mirrored to a 1-year cookie like `feed-prefs.js`), read once per circuit; a failed read means "all shown". Not stored server-side.
- **Filter, not query.** The data is already loaded; hiding is a client-side filter over `LoadItems`' result. **The allowlist is unchanged** — `IsCalendarEventRole` still admits only the three event groups, a followed PERSON never reaches the grid (#2937), `DefaultActiveFeedStoreMergeTests` stays green. A tracked slot the student has booked becomes `Own` (it is a commitment now), exactly as the booked badge already treats it.
- **Where the source is stamped.** `DefaultActiveFeedStore.ActualAsync` — the one place that knows which leg a tracked row came from (followed teachers → `FollowedTeacher`, followed studios → `FollowedStudio`, the actor-follow leg → `FollowedTeacher`). The component never infers it.

### Day marks — past and weekend (#7180)

Two static marks, explained by the legend, never togglable:

- **Past.** An event whose `EndUtc` is before now draws a muted spine (`fcal-line--past`, tone only — the colour and the source word stay, the line recedes) in the Month cell. Week rows already carry the §6c past-mark; unchanged.
- **Weekend.** Saturday and Sunday are tinted by colour: Month — the cell plane (`fcal-cell--weekend`) and the column header; Week — the day-name label (`fcal-week-day--weekend`). The tint is a tone plane, never a border or shadow (§5), and it yields to the today / selected lift.
- Legend entries: «Минуле» (muted bar) and «Вихідні» (tinted square), static chips.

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
