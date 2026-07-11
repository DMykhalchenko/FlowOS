# Event detail (`/me/event/{SlotId}`) — page spec

| field | value |
|---|---|
| **Route** | `/me/event/{SlotId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/EventDetailPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | [`./mockup.html`](./mockup.html) *(ratified; canon: page-canon §8a "Event detail + registration"; supersedes the retired `event-detail` reference mockup)* |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The «детальніше»/«записатися» destination for an event slot — a faithful implementation of page-canon §8a's event-detail эталон: hero photo-slot + info line-rows + capacity meter + contextual dock whose primary action changes by booking state. **Cross-reference:** this route is the **deep-link/direct-URL** form of the surface; the same body renders as the `EventDetail` component inside `/me/feed`'s `FlowMasterDetail` slot when a Стрічка card is tapped (`FeedPage.OpenItem`) and inside the calendar — see `../feed/spec.md` → *Item-open detail*.

## Component inventory

Skeleton loading blocks (`ev-skel--hero`/`ev-skel--row`) · info line-rows with `FlowIcon` leads (schedule; and the **hall/зал** row — `room` icon + hall name, from `ScheduleSlot.HallId` via `GetEventDetail`, shown only when the slot has a hall, #2096) · a capacity meter (`ev-cap-track`/`ev-cap-fill`, CSP-safe bucketed-class width per the #602 workaround pattern) · a contextual dock (`ev-dock`, 2–3 keys depending on state) · two bottom-sheets (register pay-timing choice; cancel with reason).

## Behaviour

Implements page-canon §8a's contract precisely:
- **Booking ≠ payment**: «Записатися» opens a sheet offering **Візит з абонемента / Оплатити зараз / Оплатити після** — presence, not payment, constitutes the booking act.
- **States drive the dock** (`EventDetail.RefreshDock`): «Закрити» is present in **every** state (including loading/error/not-found, so the morphed dock is never a dead end); when the slot is loaded it adds exactly one state action — free → «Записатися» (primary); full → «Долучитись» (waitlist, primary); already-booked → «Скасувати» (danger). A host who can edit the slot additionally gets «Провести заняття» (the roster sheet, #2278) on a non-cancelled class. There is no payment key and no «В календар» key on this dock.
- **Trust-aware cancellation**: the cancel sheet requires a non-empty reason before the confirm button enables, warns that cancelling without a reason may affect trust, and offers a "notify the teacher" checkbox (default checked) — matching §8a's "from registration the student is a trust actor" note.
- Capacity is shown as `Вільно N з M` (free) or `Немає вільних місць` (full), with a 10%-bucketed fill meter (CSP-compliant class name, not an inline `style=` width).
- A confirmed booking is flagged inline (`ev-banner`, "Ви записані") above the dock.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton hero + two skeleton rows, `aria-busy` on the hero block. |
| partial failure | Plain error text + a "Спробувати знову" (Try again) retry link — reloads via `LoadAsync`. |
| not-found | Distinct plain message ("Подію не знайдено") when the client returns a null model — no confirm/action affordance. |
| mutation pending | `_busy` disables the relevant dock action during register/waitlist/cancel calls. |
| mutation success / failure | A single `_notice` string surfaces the outcome inline (role="status") — success and failure share the same styling (see Discrepancies, no visual distinction between the two). |
| validation failure (cancel reason) | The cancel sheet's confirm button stays `disabled` while the reason field is blank — inline gate, not a submit-time error message. |

## Discrepancies / backlog

- ~~**Unreachable from Стрічка.**~~ **RESOLVED (#2004/#2409/#2410)** — tapping a feed card opens this surface: `FeedPage.OpenItem` sets `_selectedSlot` (`FeedPage.razor:603`), wired from `FlowCard`'s `OnOpen` (`FeedPage.razor:239`), and the calendar does the same (`CalendarPage.razor:64`). This bullet mirrored the identical stale claim `../feed/spec.md` retracted in #2423 and was left behind here (canon-rot sweep #2449).
- ~~**Payment action is permanently disabled**~~ and ~~**«В календар» dock key is also permanently disabled**~~ — **STALE, removed (#2449).** Neither key exists: `EventDetail.RefreshDock` (`EventDetail.razor:372-391`) builds only Закрити / Провести заняття / Скасувати / Долучитись / Записатися, and the string `незабаром` has no occurrence anywhere under `src/Web` outside unrelated localization entries. Payment from the event detail is simply **not built**, which is a different (and honest) statement from "built but permanently disabled".
- **Success/failure notices share one style** — `_notice` is a single plain `<p role="status">` regardless of whether the outcome was success ("Готово — ви записані") or failure ("Не вдалося записатися") — page-canon §8's mutation-success/mutation-failure states are supposed to be distinguishable; here they read identically.
