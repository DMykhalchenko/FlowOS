# Event detail (`/me/event/{SlotId}`) — page spec

> **D26 (DEC-274, DEC-275, owner 2026-10-13):** the sheet of a booked class — «Де», «Що взяти»; «Зберегти як» in the dock (calendar, Wallet, #9239); after the window «Скасувати без повернення» (the window is the slot owner's); it exists for a slot with no studio too.

**The sheet of a booked class (D26-B1/B2/K4/K6, #7479).** Phone: `BookedSheet` (inside the free-cancellation window) and `BookedSheetLate` (after it); 1440: `DeskBooked`. Rows, top to bottom: title · «Записано · хто · де» · the time with «через N хв» · «Де» (the address with its refinement, «Маршрут») · «Що взяти» (the slot's `WhatToBring`, #7476; the row is absent when it is empty) · «Скасувати». «У календар» and «У Wallet» are no longer pills of the body (#9239): the dock carries ONE key «Зберегти як» before the cancel key.
- **«Скасувати»** reads the slot OWNER's window (DEC-274 item 3, #7475) — one value for the line and the key. Inside it: «безкоштовно до HH:mm», the dock key «Скасувати запис». After it: «без повернення оплати» with «вікно минуло о HH:mm · місце піде першому в черзі», and the dock's only key «Скасувати без повернення» (danger colour). No «Назад» in the dock: a sheet closes by swipe, scrim or Esc (D52-E2). A class that has begun offers no cancel.
- **«Зберегти як»** (#9239; boards `BookedSheetSaveAs`, `BookedSheetSaveAsCalendar`, `BookedSheetWallet`, `DeskBookedSaveAs`, `DeskBookedSaveAsCalendar`, `DeskBookedSaveAsWallet`) is the dock key before «Скасувати запис» (on 1440, the foot of the panel); it opens one FlowSheet with two options. **«Запис у календар»** opens the block of D21-C1 (Google / Apple / Outlook). **«Запис у валлет»** is inert, with a plain refusal, until the Wallet task exists (D26-K6). The key is absent while the booking owes payment (`EventStudentUnpaid`: «Сплатити · Скасувати запис») and the dock never grows past three keys.
- The sheet exists for a slot with no studio: the place is the slot's own address, the window the teacher's.

| field | value |
|---|---|
| **Route** | `/me/event/{SlotId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/EventDetailPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Board** | `canvas/Detail.html`, `canvas/EventStudent.html`, `canvas/EventQueue.html`, `canvas/EventMoveReceive.html`, `canvas/DeskDetail.html` (1440, not booked, #8254), `canvas/DeskBooked.html`, `canvas/BookedSheet.html`, `canvas/BookedSheetLate.html`, `canvas/Pay.html`, `canvas/TakeSeat.html`, `canvas/SubstStudent.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` *(ratified; canon: page-canon §8a "Event detail + registration"; supersedes the retired `event-detail` reference mockup)* |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The «детальніше»/«записатися» destination for an event slot — a faithful implementation of page-canon §8a's event-detail эталон: two people rows + a place block + a fill-and-price line + a pay choice + one status line + a contextual dock whose single Primary key changes by booking state (`components/EventDetail/spec.md` is authoritative for every rule; revised #6668). **Cross-reference:** this route is the **deep-link/direct-URL** form of the surface; the same body renders as the `EventDetail` component inside `/me/feed`'s `FlowMasterDetail` slot when a Стрічка card is tapped (`FeedPage.OpenItem`) and inside the calendar — see `../feed/spec.md` → *Item-open detail*.

## Component inventory

Skeleton loading blocks (people rows · place block · fill-and-price line · pay-choice row) · mirrored identity rows (a 44px teacher row reading left to right, a 28px studio row as its right-aligned mirror; no follow control) · a divider · a place block (an 88px thumbnail of `EventDetailViewModel.HeroImageUrl` = `CoverImageUrl ?? HallPhotoUrl`, beside a four-row column: title, day · time, duration, and the fill as six dots + the exact ratio) · the description · a second divider · the price-and-payment group (the price with any discount badge, then a pay-choice `<fieldset>` of full-width radio rows or one fact line) · a status line and a cancellation-terms line · a contextual dock (`Назад` + one Primary key, plus the owner/booked keys by state). The student's cancel asks for no reason (#9045: no field, no blocked key, no trust warning); the host's cancel-class step keeps its required reason as a step of the body, never a sheet.

## Behaviour

Implements page-canon §8a's contract precisely:
- **Booking ≠ payment**: the pay-timing choice — **Візит з абонемента / Оплатити зараз / Оплатити після**, whichever the studio can honour — is on screen from the start; «Записатися» books with the selection in one tap. Presence, not payment, constitutes the booking act.
- **States drive the dock** (`EventDetail.RefreshDock`): «Назад» is present in **every** state (including loading/error/not-found, so the morphed dock is never a dead end); when the slot is loaded it adds exactly one state action — free → «Записатися» (primary); full → «Долучитись» (waitlist, primary); a priced class → «Записатися» (primary — the **only** Primary in the dock, whichever pay option is selected); already-booked → «Скасувати» (danger). A host who can edit the slot additionally gets «Провести заняття» (the roster step, #2278) on a non-cancelled class.
- **Trust-aware cancellation**: the cancel step requires a non-empty reason before the confirm key enables, and warns that cancelling without a reason may affect trust — the warning names where the reason GOES («вона зберігається в записі про бронювання»), not a message it triggers. Those two controls are the whole of §8a's "from registration the student is a trust actor" note here. **There is no "notify the teacher" checkbox, and that is a decision, not a gap (#3683, reaffirmed by the owner on 2026-08-27 in #4496).** See `components/EventDetail/spec.md` for the full record; the short form is that the studio IS always told a seat came back, so the control would not have been consent for a message — it would have been a switch for making a cancellation invisible to the studio. This line asserted the checkbox for months after #3683 removed it, which is how #4496 came to be filed as a defect in the code.
- Capacity is the fourth row of the place block beside the picture: six occupancy dots and the ratio «N з M» (the feed card's idiom); the price («150 ₴ ~~350 ₴~~») opens the price-and-payment group below the second divider.
- **A booked student who still owes** (board `EventStudentUnpaid`, ratified #9418; #10175): the booked panel carries the ochre top block «Оплатіть до чт 15:00 · 300 ₴» (the time alone when the deadline falls today, «Оплатіть · 300 ₴» when the booking has none) with the line «інакше місце звільниться для черги» under it — drawn only when there IS a deadline — in place of the «Вартість» row and the «Очікує оплату» pill (14/600 and 12.5/500, padding 10 12, radius 12; tokens `--ouchre` fill and line, `--ouchre-ink` text, not the board's literal colours). The dock is «Скасувати запис · Оплатити» — the main key on the right, with the ₴ icon (owner 12.11: the board's render, not its note «Сплатити · Скасувати запис»).
- A confirmed booking is flagged by **one** status line under the fill-and-price line — «✓ Ви записані · Очікує оплату» — not a banner plus a notice (a booking that owes draws the ochre top block above instead of the pill). On the pay step (`Step.Pay`, #6655) the dock reads «Назад» + a Primary «Оплатити» that starts the same checkout as the body button — see `components/EventDetail/spec.md`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton people rows + place block + fill-and-price line + pay-choice row, each reserving its loaded height, `aria-busy`. |
| partial failure | Plain error text + a "Спробувати знову" (Try again) retry link — reloads via `LoadAsync`. |
| not-found | Distinct plain message ("Подію не знайдено") when the client returns a null model — no confirm/action affordance. |
| mutation pending | `_busy` disables the relevant dock action during register/waitlist/cancel calls. |
| mutation success / failure | A single `_notice` string surfaces the outcome inline (role="status") — success and failure share the same styling (see Discrepancies, no visual distinction between the two). |
| past (sealed) | #6364. The capacity block reads «Присутні N з M». The person who taught the class (a Present Teacher/Host part on its occurrence, checked server-side) also sees the «Присутні» name list in place of «Хто записався». Everyone else sees the count only. The dock is unchanged: booking keys are already withheld once a class begins. Full rule: `components/EventDetail/spec.md` → *A class that has happened*. |
| validation failure (cancel reason) | The cancel step's confirm button stays `disabled` while the reason field is blank — inline gate, not a submit-time error message. |

## Discrepancies / backlog

- ~~**No hero photo, despite the canon calling for one.**~~ **RESOLVED (#2095).** page-canon §8a always described the эталон as "hero photo · info line-rows · capacity meter · contextual dock", but through #2004's extraction neither `EventDetail.razor` nor this mockup ever grew an image band — the hero was text-only (studio context + title + teacher). #2095 threads `ScheduleSlot.CoverImageUrl` end to end (upload on the create/edit form → `EventDetailDto`/`EventDetailViewModel` → the `ev-hero-photo` band above) and fills the gap this bullet used to name.
- ~~**Unreachable from Стрічка.**~~ **RESOLVED (#2004/#2409/#2410)** — tapping a feed card opens this surface: `FeedPage.OpenItem` sets `_selectedSlot` (`FeedPage.razor:603`), wired from `FlowCard`'s `OnOpen` (`FeedPage.razor:239`), and the calendar does the same (`CalendarPage.razor:64`). This bullet mirrored the identical stale claim `../feed/spec.md` retracted in #2423 and was left behind here (canon-rot sweep #2449).
- ~~**Payment action is permanently disabled**~~ and ~~**«В календар» dock key is also permanently disabled**~~ — **STALE, removed (#2449).** Neither key exists: `EventDetail.RefreshDock` (`EventDetail.razor:372-391`) builds only Закрити / Провести заняття / Скасувати / Долучитись / Записатися, and the string `незабаром` has no occurrence anywhere under `src/Web` outside unrelated localization entries. Payment from the event detail is simply **not built**, which is a different (and honest) statement from "built but permanently disabled".
- **Success/failure notices share one style** — `_notice` is a single plain `<p role="status">` regardless of whether the outcome was success ("Готово — ви записані") or failure ("Не вдалося записатися") — page-canon §8's mutation-success/mutation-failure states are supposed to be distinguishable; here they read identically.
