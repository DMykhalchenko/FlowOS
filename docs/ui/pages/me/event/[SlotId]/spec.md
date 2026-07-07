# Event detail (`/me/event/{SlotId}`) — page spec

| field | value |
|---|---|
| **Route** | `/me/event/{SlotId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/EventDetailPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | [`./mockup.html`](./mockup.html) *(ratified; canon: page-canon §8a "Event detail + registration"; supersedes the retired `brand-assets/pages/event-detail.html`)* |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The «детальніше»/«записатися» destination for an event slot — a faithful implementation of page-canon §8a's event-detail эталон: hero photo-slot + info line-rows + capacity meter + contextual dock whose primary action changes by booking state. **Cross-reference:** this page is currently **unreachable from `/me/feed`** — see `../feed/spec.md` Discrepancies, Стрічка's `OpenItem` handler is a no-op, so a real user only reaches this page via a direct URL today.

## Component inventory

Skeleton loading blocks (`ev-skel--hero`/`ev-skel--row`) · info line-rows with `FlowIcon` leads (schedule; and the **hall/зал** row — `room` icon + hall name, from `ScheduleSlot.HallId` via `GetEventDetail`, shown only when the slot has a hall, #2096) · a capacity meter (`ev-cap-track`/`ev-cap-fill`, CSP-safe bucketed-class width per the #602 workaround pattern) · a contextual dock (`ev-dock`, 2–3 keys depending on state) · two bottom-sheets (register pay-timing choice; cancel with reason).

## Behaviour

Implements page-canon §8a's contract precisely:
- **Booking ≠ payment**: «Записатися» opens a sheet offering **Візит з абонемента / Оплатити зараз / Оплатити після** — presence, not payment, constitutes the booking act.
- **States drive the dock**: free → «Закрити» + «Записатися»; full → «Закрити» + «Долучитись до черги» (waitlist); already-booked → «Скасувати» (danger) + a disabled «Оплатити» (payment not yet wired — see Discrepancies) + a disabled «В календар».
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

- **Unreachable from Стрічка** (see `../feed/spec.md`) — the primary path a student would realistically use to reach this page (tapping a feed card) is currently a no-op. This is the single biggest functional gap discovered across the Member facet in this pass.
- **Payment action is permanently disabled** (`title="Оплата — незабаром"`, hardcoded `disabled`) — the already-booked dock always shows a payment key that can never be pressed, rather than omitting it until the feature ships.
- **"В календар" dock key is also permanently disabled** with no explanation — same pattern as the payment key: present, inert, unlabelled as to why.
- **Success/failure notices share one style** — `_notice` is a single plain `<p role="status">` regardless of whether the outcome was success ("Готово — ви записані") or failure ("Не вдалося записатися") — page-canon §8's mutation-success/mutation-failure states are supposed to be distinguishable; here they read identically.
