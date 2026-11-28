# Find a hall («Знайти зал», `/practitioner/find-hall`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/find-hall` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/FindHallPage.razor` |
| **Layout** | MainLayout, nav-mode dock (Актуальне · Меню · Календар) |
| **Auth** | auth, **a person with a practitioner profile** (`hall_search.practitioner_required` otherwise) |
| **Archetype** | Tenant-Mobile, a **search surface**: three parameter rows over a list. Not a feed cell — see *Why not a feed cell* |
| **Mockup** | board `docs/ui/redesign/canvas/FindHall.html` (W4-03) for the page, `BookHall.html` (W4-04) for the sheet. No `mockup.html` of its own: the boards are the эталон, a second mockup would be a parallel one |
| **Эталон** | D16-R4, D16-R5, DEC-225; component-canon §4e (short sheet, D17-K1…K5), §4a (dock) |
| **Status** | slice 1 (the read) is PR #7977; slice 2 (this page — parameters, list, states — and the launcher tile) and slice 3 (the rental sheet and «Забронювати», `BookHallSheet.razor`) are built in #7361 |

## Purpose

A teacher finds a hall for an hour, in the area, and sees what it costs. **The price of the hour is the
action** — a choice, not a payment (D16-R4; rent is recorded and paid to the hall directly, DEC-221). A tap on a
row opens the rental sheet (below).

## Entry

Меню → **Викладання** → tile **«Знайти зал»** (tile id `find-hall`, track value of the existing
`workspace_tile_open` event, not a new event — same rule as `profile` / `feedback` in `pages/workspace/spec.md`).
The tile is shown only to a person with a practitioner profile. A signed-in person without one who reaches
the route by link sees the gate (*permission-denied*), not an empty page.

## Not `/practitioner/find-space`

Two different pages, neither replaces the other (owner question of 2026-10-18). `find-space` finds a **studio to collaborate with**, by the teacher's disciplines (`StudioCollaboration`, no time, no price). `find-hall` finds a **hall for an hour**, by time, duration and place, and ends in a `HallRentalRequest`. Both stay; `find-hall` does not touch `find-space` or its guards.

## Why not a feed cell

`page-canon.md` §6 folds management **lists** into feed cells. This is not a list of the actor's own records but a
**query with parameters over other people's data**: the result depends on a time, a duration and a place the
person names now, and it is not a projection of the actor's events. State kept here so the exception is a
decision, not an accident.

## Component inventory

- Header (wordmark · search · bell · role badge · account), nav-mode dock — the shell, unchanged.
- Page title «Знайти зал».
- Three **line-rows** (`FlowField` line style, §4a): **Коли** · **На скільки** · **Де**. Each opens its own picker.
- A result **summary line** (board FindHall): «Вільні о HH:MM» on the left (13/700) and the sort «за відстанню» on the right (12), over a 1 px hairline; the count «N залів» is the trailing value of the **Де** row, shown only while a list stands. The price of a row is a pill (36 px, 13/700, the take tint), the same for a paid hour and for «безкоштовно». On a phone the title stands in the shared band (`--screen-top-gap`, #10114), so the column adds no room above it.
- Result rows (a list, `FlowFeedItem`-style row, one mobile-width column).
- Rental sheet (slice 3) whose one key, «Забронювати», is the main key of the app dock (no «Назад», D52-K1).

## Parameters («коли · на скільки · де»)

| Row | Value | Picker |
|---|---|---|
| Коли | date + start time, e.g. «ср, 14 жовт · 18:00». Default: the next full hour today. A day within **14 days** (`hall_search.date_out_of_range`) | native date/time on touch (§4 mobile rules); a date field on desktop |
| На скільки | **1 – 8 hours**, in the board's steps: 1 · 1,5 · 2 · … (`hall_search.duration_invalid` beyond) | a segment on the sheet, not a free field |
| Де | a **point or district + radius**, e.g. «Поділ · до 2 км», radius up to **100 km** (`hall_search.radius_invalid`) | a sheet with a district search; the radius as a segment |

The point is a **parameter of the request and is not stored**: the page keeps it in the URL query of the
open page and nowhere else. A remembered «last district» may live in the browser (`localStorage`, in a try/catch,
the page works without it); it reaches the server only inside a search. *(Proposal of this spec — the owner's
ruling fixes only «not stored».)*

Changing any row searches again (debounced; the previous list stays until the new one arrives, with the
loading mark, to avoid a jump).

## Result row

`Hall name · Space name` on the first line; on the second **distance · amenity marks**; on the right **the
price**.

- **Amenity marks** as on the board: ⚡ the generator, «укриття» (shelter) with its distance when the studio gave it,
  and the other D48 conditions the board shows («душ»), or «без живлення» for a hall with no generator; one line,
  no wrapping. A mark carries a text, never colour alone (D41-R1).
- **Price:** «450 ₴/год» — the hour price; when the studio lets this teacher in free: the green word
  **«безкоштовно»** (`FreeForSearcher`; nothing else about who else is let in free is ever shown).
  The evening rate is not on the row.
- **Preview:** the hall's own photo (`HallPhotoUrl`) → else the space's cover (`CoverKey`) → else **no
  preview** (the row is text only, no placeholder block).
- **Order:** by distance, then price; the first **30** and a quiet line-link **«Показати ще»**.
- **Target:** the whole row is one ≥ 44 px target.

## Required states (page-canon §8)

| State | When | Shows |
|---|---|---|
| loading | first search | row skeletons of the final height, 150 ms show-delay |
| ready | ≥ 1 result | the list |
| empty | no area chosen yet (no «Де») | the three rows and one line «Оберіть район, щоб побачити зали» — no list, no illustration |
| no match | the search ran and found nothing | «Вільних залів не знайдено» + «Змініть час або район» (no button) |
| error | the request failed | the **yellow plate above the list** (the person is not at fault, D45-V7) with the `TraceId` and **«Спробувати ще раз»**; a retry is idempotent |
| permission-denied | no practitioner profile | one line with the code's copy («Шукати зал можуть викладачі. Додайте профіль викладача.») and the activation link that already exists in the role badge |

A typed error from the search shows its `DomainErrorLocalizer` text (uk/en) next to the row it concerns
(duration, date, radius → under the row; the profile error → the gate). Nothing prints a raw code.

## Rental sheet (slice 3, `BookHall.html`, `BookHallSheet.razor`)

The sheet follows the short-sheet rule §4e (D17-K1…K4): the title and «who / where» («Камерний зал / Простір
Дихання · 600 м»), the **time line** «18:00 – 19:30» with the date on the right (the duration is not
written) — a request for 1,5 h is a window of 90 minutes (the half-hour step of `RentalTerms`); the search reads a day hour by hour, so 1,5 h from 18:00 is offered only when 18:00 and 19:00 are both free (a half-hour that is free inside a busy hour is not offered, never the reverse), then fact rows: **duration as a segment** (1 · 1,5 · 2 год), **«Залу напряму · 600 ₴»** (text:
the platform takes no payment), **«Підтвердження · вручну / автоматично»**, and — **only for a hall confirmed automatically** (board `BookHall`; a hall confirmed by hand draws no switch, board `BookHallManual`, D52-X45) — the switch
**«Одразу створити заняття»** (on by default) which opens the event wizard with the hall and the time. Dock:
**«Забронювати»** alone — the main key of the app dock (board BookHall; no «Назад», D52-K1: the sheet closes by a swipe or a tap beside it; after a request the key reads «Закрити»). A request that is over the quota or declined shows the typed error copy of
`hall_rental.*`. Until the event wizard is on (`Release.Scheduling.EventWizard` and `Release.Scheduling.EventWizardSelf`), the switch is hidden. With it on, a successful request opens `/admin/schedule/new` as a personal class in this rented hall, the date, time and length of the sheet (`HallRentalPrefill`, #8046).

**After a hall confirms by hand** (D52-X45, #11646) the class is made from the notification «Оренду підтверджено»: its detail's main key «Створити заняття» (board `EventDetailRental`) opens the same prefilled wizard. When the rented time has already started, or the wizard is off, the notification keeps its earlier destination (the spaces view) and the key «Відкрити».

## Privacy — what a studio publishes for rent and what it does not (owner, 2026-10-18)

Copied word for word from the owner's ruling of 09:30 and its amendment of 10:25; the shape of the read is
pinned by `FoundHallPrivacyTests`.

1. **Only halls for which the studio itself turned `IsRentable` on and which have `RentalTerms` are in the
   result** (B-1). A suspended or blocked space has no halls in it.
2. **The teacher sees only what the studio publishes for rent:** the hall's and the space's name; the space's
   address (public on `/s` already); the distance; the hour price; the D48 amenities (⚡ generator,
   shelter); «Години для оренди»; the free hours.
3. **Occupancy is only «вільно / зайнято», with no reason.** The studio's own classes, other rentals, names,
   instructors and enrolled people are never shown to an outside teacher. (`GetHallOccupancyQuery`
   tells Free / OwnSchedule / Rented apart; only «busy» leaves the server.)
4. **The teacher's position is not stored.** Distance is counted from the point or district in the request.
5. **Only a signed-in person with a practitioner profile can search.** The test is the **profile**, not the
   Teacher role (owner, 2026-10-18 14:20, DEC-368): the tile and the server read the same thing, and the
   server refuses with `hall_search.practitioner_required`.

Amendment of 10:25: the hall's photo is given out (the studio publishes it); a studio the searcher runs as
Host is not offered back (they dispose of their own halls directly) — a studio where they only teach stays;
a `Pending` request does not make an hour busy (the host confirms, the first confirmed wins).

**One `Pending` request per hall, window and renter (owner, 2026-10-18 14:20, #8008, DEC-368).** «Одна
Pending-заявка на пару (зал, окно, арендатор), повтор — идемпотентный ответ.» A second request for the same
hall, the same window and the same renter does not create a second row: it returns the answer of the first.
This is what makes «Спробувати ще раз» safe (*Required states*, *error*). It is **P1** and it blocks
turning `Release.Leasing.FindHall` on in **production**, not at staging.

## Behaviour

- Reads through `IFindHallClient` (`FindHallClient`, a fresh DI scope per call — ADR-0014); the page never
  holds a handler or a repository. The caller passes `OwnStudios` from the session.
- A row tap opens the rental sheet with the hall, the day and the chosen start; the start defaults to
  the first free start the search returned.
- Phone first at 390 px: one column, rows ≥ 44 px, the sheet is a bottom sheet (centred dialog only from
  tablet); safe-area padding under the dock; both themes; no hover-only affordance; body ≥ 16 px.
- Keyboard: tab order follows the visual order — rows, summary, list, «Показати ще».

## Discrepancies / backlog

- **Built differently from the text above, on purpose, until the read grows:**
  - *Duration* is whole hours (1 · 2 · 3 · 4 · 6 · 8): `FindFreeHallsQuery.DurationHours` is an `int`, so the board's 1,5 h step needs a
    read that takes minutes.
  - *Shelter* shows as the catalogue's name only («Укриття»): `FoundHall` carries amenity **keys**, not the detail (the shelter's
    distance, «в будівлі»), so «укриття 150 м» of the board needs the read to return the detail.
  - *The sheet's duration* is whole hours too (the same list as the page); changing it re-runs the search, and when the start is no longer free the
    sheet says so and turns «Забронювати» off. The sum is priced by `RentalTerms.PriceOf` through `IRentHallClient`, never by arithmetic in the page.
  - *«Показати ще»* asks the read for 30 more (up to 100) instead of paging.
- The «last district» convenience (`localStorage`) is not built; the point is kept in the page's state only, not in the URL query.

## The head stays, the rows scroll (#9462, page-canon §2)

A list page on the shared mechanism: the title and the search («коли · на скільки · де») stay under the app header; the summary, the notes and the halls are the one scroller (`flow-list-scroll`). The column keeps the position it had (title at 94 on a phone, 102 from 768).
