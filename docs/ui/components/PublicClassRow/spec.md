# PublicClassRow — spec

| field | value |
|---|---|
| **Type** | `PublicClassRow` (the row of the classes list's agenda; the price and fill parts of the week row stay `PublicClassPrice` / `PublicClassCapacity`) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/PublicClassRow.razor` (+ `.razor.css`) |
| **Canon** | [`../../pages/s/[Slug]/classes/spec.md`](../../pages/s/[Slug]/classes/spec.md); DEC-190 D1 — the moment row (time · title · state) is used on `/s/{slug}/classes`, the person is text with no avatar |
| **Vocabulary** | *(read-only display primitive)* |
| **Board** | `canvas/SpaceSched.html` (the «Розклад» sheet's row), `canvas/SpaceClasses.html` and `canvas/SpaceClassesMonth.html` (a long name with its seats), `canvas/DeskSpacePublic.html` (the same row, wider) — via [`board-index.md`](../../redesign/board-index.md) |
| **Screen map** | W7-02 (`/s/{Slug}/classes`) |
| **Status** | **ratified** — owner 2026-10-27 (team chat, #8390): the agenda's cards become moment rows by `SpaceSched`; `/classes` stays the indexable catalogue |

The agenda of `/s/{Slug}/classes`, and the month view's tap-day panel, draw each class as ONE row, the way the front door's sheet does
(`StudioScheduleSheet`): a 52px time column, the title over the person, and the action pill on the right. It replaces `PublicClassCard`.

## Anatomy

| part | what it shows |
|---|---|
| **time** | `HH:mm` in the studio's time zone, 16/600, tabular figures |
| **title** | the class title, 15/600, one line, ellipsis |
| **detail** | the teacher's name as text, 13px (no avatar, DEC-190); `· N місць` is joined only when 4 places or fewer are left (the sheet's rule); a full class reads `Заповнено` in the warm ink instead. The seats are never cut (D52-K34, #13776): beside a name too long for both they take the next line, without the dot, and the row stays 56px. Drawn by `PersonSeats`, which the sheet «Розклад» uses too |
| **pill** | the right-hand action: the price (`300 ₴`), or `безкоштовно` for a free class and for an unpriced one (#3391 — an unpriced slot is booked with no payment, #2981, and a discovery list never leaves the price blank) |

Row: 56px high, one hairline under it (`--line-soft`), no box and no gap between rows.

## States (one derivation, text plus shape — never colour alone)

| state | condition | detail | pill |
|---|---|---|---|
| open | open, places left | teacher (+ places when ≤ 4) | price / `безкоштовно`, a link to `/s/{slug}/book/{id}` |
| full | open, no places left | teacher · `Заповнено` (warm) | `У чергу` (outline), a link to the book route, which owns the waitlist |
| individual, taken | an individual session with its seat taken | teacher | `Зайнято` (inert — a taken individual seat has no queue) |
| started | the class has begun | teacher | `Запис закрито` (inert) |
| cancelled | cancelled | teacher, the title struck through | `Скасовано` (inert) |
| booking closed | the studio is not accepting bookings (#3745) | as open | the price, inert (no link) |

The pill is the only interactive part of the row; its accessible name is `Записатися: {title}`.

## What a moment row does not carry

The card it replaces drew a cover thumbnail, the studio's class blurb with its expand toggle, a 24px teacher face, the
`Початок / Тривалість / Записані / Ціна` fact rows, and the individual/online marks. None of these is on `SpaceSched` or
`DeskSpacePublic`, and DEC-190 D1 forbids the avatar, so the row does not draw them. The booking page (`/s/{Slug}/book/{SlotId}`) still
shows the cover, the blurb and the fact rows.

## Wide (the desktop month's chosen-day rows)

Board `DeskSpaceClassesMonth`: `Wide="true"` makes the row 62px high on a 72px time column (19/600), the title 16/600, the pill 38px. The detail
line is the person and the hall (`Олена Коваль · Світлий зал`) and the seats get a column of their own before the pill — `N місць`, or `Заповнено`
(`--fire-ink`) when none are left; it is empty for a cancelled, started or individual class. This shape is drawn from 560px of the panel's own width (a container query: a tablet gives half the page to the photo). **In a narrower panel
(#13724, board `SpaceClassesMonth`) the same row is the list's**: a 52px time column, the seats beside the person (`Олена Коваль · 6 місць`, always, as
on that board), no hall and no column of seats, and the class's own first-class figure under its price. The list's rows (`SpaceClasses`) are not wide.

## Not on a board

The week view's slot (`DeskSpaceClasses`) is not this row: it is time, title and the seats as text in a card with a bar at the left.
