# Schedule (`/admin/schedule`) — page spec

Board: `canvas/Main.html`, `canvas/MainAlarm.html`, `canvas/SlotPause.html`, `canvas/DeskSpace.html`, `canvas/SpaceEmpty.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **D16 (DEC-225, DEC-226, DEC-229, owner 2026-10-12):** «Розклад» of a space has the switch «Заняття · Зали»; a class is created in the wizard with «Складники практики», the place «У просторі · Інше місце» and the first row of step 4 «Розрахунок із простором». Class parts and an address with no hall are domain Tasks. **Not yet in code.**
> **D17 (DEC-231, DEC-232, owner 2026-10-12):** the step «Де» of an online or hybrid class carries the «Ліміт» indicator (1 online class a week without Pro) and «Активувати Pro» in the dock; any link, the platform is recognised.
> **D18 (DEC-235, DEC-236, owner 2026-10-12):** «Зали» opens «День залу» (hours, own schedule, rented, a request); a class moved online stays in the schedule with «онлайн · не в залі».

| field | value |
|---|---|
| **Route** | `/admin/schedule` — **a redirect, not a screen**. The create/edit forms (`/admin/schedule/new`, `/admin/schedule/{SlotId:guid}/edit`) are unchanged (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Schedule/ScheduleListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=studio&view=all` since #6269 — the «Усі» sub-view of the Host «Розклад» cell; the older `?group=slots` form still resolves through `FeedGroupPolicy`'s permanent per-facet alias) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Заняття» · page-canon §6 |
| **Status** | **retired as a screen (#2532, epic #2473)** — the tenth surface folded. |

## This fold built the cell that was missing

The studio already had feed cells for its classes — «Студія» and «Розклад» — but they show only slots that are **BookingOpen *and* have an instructor** (`GetHostFeedQuery` → `GetBookingOpenByDateRangeAsync`, then `.Where(s => s.InstructorId.HasValue)`).

So a **DRAFT class is invisible in the app entirely**: it exists, it has a time, and it is on **nobody's screen**. The only place it could be seen was this admin list. **Folding the list away without a home for drafts would have left the studio blind to the classes it has not opened yet** — the fold would have *lost* something real while looking tidy.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list slots (paged) | the **drum** — every class, any status, on the ordinary time axis. Status **marks** the row; it does not move it. |
| **Check availability** (lazy per-slot fetch) | the sheet reads **capacity**. That is what the check really was. |
| **Open for booking** | a dock key on `SlotDetail`, **Draft only** (the domain refuses re-opening). |
| **Cancel** (+ reason code) | a **danger** dock key, **reason first** — a cancellation without a reason is not auditable — and never on an already-cancelled class. |
| **New slot** | a group-level trigger on the cell. |

## Why `SlotDetail` and not `EventDetail`

`EventDetail` is the class **as a student sees it**, and it cannot even resolve a Draft — `GetEventDetail` returns nothing for one (verified live: the sheet renders «Подію не знайдено»). Making it resolve drafts would change what a *class detail* means for **every** viewer, which is a decision of its own and not a fold PR's to take.

## «Зали» inside «Розклад» (#7360 slice 2 — board W4-01 `docs/ui/redesign/canvas/Halls.html`)

Owner answers of 2026-10-18 11:05 (all «a»): the surface is built exactly so.

- **Switch.** A separate two-option `FlowSegmented` «Заняття · Зали» above the cell body — not a fourth sub-view segment (the plate «Відкриті · Чернетки · Усі» has zero slack at 390 px). It exists only in the studio cell (`studio`) and only for a space with at least one hall; a space with none shows no switch at all (Q1, Q2). «Зали» replaces the cell body and takes the plate with it; «Заняття» is unchanged. The mode is held in the page (a reload opens «Заняття»); one link opens «Зали» — `?group=studio&view=halls`, the menu's «Запити на оренду» while requests wait (#11641), and choosing «Заняття» takes the `view` out of the address.
- **Day row.** Seven days from today on the studio's own calendar; under each, `N год` — the sum of free hours over ALL the studio's halls (Q3), counted **within the strip's 07–22 window** so the number is what the strips show (a hall let from 06:00 to 23:00 says 15, not 17). A tap picks the day the strips show.
- **Strip.** One per hall, 15 equal hour cells 07–22 on the studio's clock, no labels: free `--tint-press`, rented `--take`, own schedule `--sumi-3`; an hour that is not offered (outside the hall's rental hours, or already begun) is an **empty cell**, never a fourth colour and never read as free (Q6). The strip's accessible name lists the free ranges. The hour and evening price sit on the right.
- **A hall not for rent** (no `RentalTerms`, or switched off) stays in the list with its own schedule only, no free tint, no price, and the note «Не здається» (Q7).
- **States.** Skeleton while loading; `FlowErrorState` with retry on a failed read; the switch itself is simply absent if the check «has the space a hall» fails.
- **«Запити на оренду» (slice 3, D16-R3).** Under the strips, a block of the requests that still wait for the studio: per row the window on the studio's clock («ср 18:00–19:00»), the requester short («Марія Б.», «Викладач» when the person has no profile name) and the hall, and one key «Підтвердити» through `ConfirmHallRentalHandler`. Only what the domain would still confirm is listed — `Pending` and a window that has not begun — so a key is never offered that the domain turns down. Under automatic confirmation there is no block (the request is confirmed in the same unit of work as the asking). While one answer runs the other keys wait; a refusal (`window_taken`, `not_pending`, quota, …) is shown under its row in words, and the list and the strips are read again either way. No «Відхилити» here: the board has none (a decline is the requester's reading of silence until the window starts).
- **From «Потребує дії» (#11641, board `RentRequest`).** The row of a request opens its sheet over the page: the requester's name and the hall, the time line, «Оренда» with the sum the confirmation records, and the one key «Підтвердити» (`HallRentalRequestSheet`); a request that can no longer be confirmed says so.
- **Not in this slice.** «День зала» and the mark «онлайн · не в залі» (Q5), «Потребує дії» on «Актуальне» (Q4, a separate feature on `ActionItem`), «Правила оренди» (the premises wizard, #7359).
- **Who.** The studio cell is given only to the Host facet and the tenant is the signed-in host's from the session; the client takes it from the caller like every Web client, and the confirmation goes through a tenant-scoped command (the landlord's tenant IS the enforcement, `ConfirmHallRentalCommand`). There is no separate owner-versus-administrator check at this seam.
- **Money.** Whole hryvnias when the price is whole, kopecks when it is not (`FoundHallText`, the one place a hall's money is worded).
- **Side column and «Правила оренди» (#9047, board `DeskHalls`, owner 2026-10-29).** From 1024 px the view is two columns, 40 px apart: the halls (day row, strips, legend) fill the left, and a 340 px column to the right holds «Запити на оренду» and, under it, the row «Правила оренди» with the studio's rules in one line («вручну · від 1 год»). The row opens the same sheet as on `/practitioner/venues` (`HallRulesSheet`, board `HallRules`); it is absent when the studio never set any rules or the read fails. On the phone (board `Halls`) the column is not beside but below: legend, then the requests, then the row. The width of the left column itself is #9031.
- **Code.** `SpaceHallsView.razor` + `SpaceHallsClient` (a fresh DI scope per call, ADR-0014); the read is `GetHallOccupancyHandler` with the hall's `RentalTerms.Hours` as the offered hours.

- **«Шукають зал»** (D52-X63b/X63t/X63x, `Release.Leasing.SeekHall`; boards `HallsSeek`, `HallsSeekClosed`). A teacher with an active collaboration with the space is marked «вже веде у вас», not hidden. A request this space offered a hall to and the teacher fulfilled elsewhere stays one quiet line «Ірина Ш. · пт 18:00 — запит закрито, обрано інший зал» until the request's own 30 days end, with no push; the heading counts only open requests.

## The first screen of «Розклад» (#8326 — boards `Main`, `DeskSpace`)

- **The space's head.** A Host's «Розклад» is the cell `studio`; the strip «Оплати · Розклад · Абонементи» under the space plate looked only for the Teacher's `schedule`, so a Host opened the cell under a bare title. It now carries the plate and the three tabs, «Розклад» active.
- **ONE create row.** The cell opens with «Створити заняття» alone. The second row «Імпортувати розклад» is gone (D52-R6, owner 27.10): the import has one entry, the line «Або імпортуйте з таблиці ›» at the foot of the wizard's first step of a new class (`EventWizardWhatStep`, board `EventForm`; not shown when a class is edited). From 1024 px the row is dropped as well — the head carries the key (board `DeskSpace`).
- **The rows** are `FlowClassRow` under `Release.Feed.ClassRow`, grouped by day with the weekday (`FeedDayMarkerRule`); a cell that spans one day draws no band (the rule is per cell, `ShouldMarkDays`).

## Discrepancies / backlog

- Two sheets now describe a class: `EventDetail` (the student's view, with booking) and `SlotDetail` (the studio's, with lifecycle). If they should converge, that is the decision above — and it needs its own issue.
- Anything else belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
