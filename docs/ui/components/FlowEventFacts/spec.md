# FlowEventFacts — spec

| field | value |
|---|---|
| **Type** | `FlowEventFacts` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowEventFacts.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6 (public event surfaces) · `../EventDetail/spec.md` (the order this component states once) |
| **Vocabulary** | *(read-only display primitive)* |
| **Board** | `canvas/Detail.html`, `canvas/EventStudent.html`, `canvas/EventTeacher.html`, `canvas/EventDesk.html`, `canvas/EventFacets.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **ratified** (#6825, owner 2026-10-02) |

The one fact group of a public event card: **«Початок» / «Тривалість» / «Записані»** — then, where the surface has them, **«Адреса»** and **«Ціна»** — as consecutive
rows, so a visitor reads when, how long, how full, where and for how much as one run of same-kind label/value rows (#6888). Extracted when the third surface needed the shape
(the booking card's own spec had named that trigger): the booking card, the studio-less booking card and `EventDetail`
consume it, and none keeps its own copy of the markup or CSS.

## Row shape

Every row is **label at the left** (11px, uppercase, `--sumi-3`) and **value at the right** (`justify-content: space-between`):

| Row | Label | Value |
|---|---|---|
| Start | «Початок» | the calendar date as a muted companion (`2 жовт.`, no weekday), the TIME as the value (`StudioTime.ToDisplay`); when `Visitor` is on another clock at the start, the studio's offset follows the time in the muted tone — `20:00 GMT+3` (#7257) |
| Your time | «У вас» (rendered only for an `Online` class when `Visitor` is on another clock at the start, #7257) | the same instant on the visitor's clock, in the Start row's shape — date muted, time as the value; sits directly under Start |
| Duration | «Тривалість» | «1 год (60 хв)», «1,5 год (90 хв)», under an hour just «45 хв»; «год», never «г» |
| Place | «Місце» (rendered only when `Online`, #6978) | the word **«Онлайн»**, in the same value style as the duration — never a hall name or an address; sits between Duration and Fill |
| Fill | «Записані» («Присутні» once a class is sealed) | `FlowFillDots` — six dots and «N з M», «Заповнено» in place of the dots once full — **on the same line as the label** |
| Address | «Адреса» (rendered only when `Address` is given) | the address as a **link with the `location-pin` `FlowIcon`** (14px) before the text, right-aligned; a long address wraps inside the value column (`min-width: 0`), the row never overflows at 390px |
| Price | «Ціна» (rendered only when `Price` is given) | the amount, 20px/600; «Безкоштовно» in `--take-ink` |

The fill is **one row**, never the label above its value (owner, 2026-10-02: «Записані» + dots and «N з M» on one line directly
under «Тривалість»). **The price is a row of its own (#6888, owner 2026-10-02)** — it used to share the «Записані» row
(«0 з 10  111 ₴»), which made the fill value read as two things. The order is fixed: **Початок, У вас (online, another clock only), Тривалість, Місце (online only), Записані, Адреса
(where the surface has one), Ціна** — the price is always last, so the eye ends the group on what it costs. `EventDetail`
passes no price (its price stays in its own section).

An **individual session** (#6767) replaces the fill with the label «Учасник» and one word (or, for the audience that already
sees the sign-up list, the participant's name) — no dots, no «N з M».

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `StartUtc`, `EndUtc` | `DateTimeOffset` (required) | — | the start row and, by their difference, the duration |
| `Booked`, `Capacity` | `int` | 0 | the fill; a sealed class passes its present count as `Booked` |
| `FillLabel` | `string?` | «Записані» | «Присутні» once sealed; also the indicator's `aria-label` lead |
| `Individual`, `IndividualText` | `bool`, `string?` | false | the single-seat reading above |
| `Online` | `bool` | false | #6978 — an online class: draws the «Місце» · «Онлайн» row (no hall, no address, DEC-163) |
| `Visitor` | `VisitorClock?` | null | #7257 — the reader's own zone, when a surface knows it and it may differ from the studio's (today only the booking widget, whose loader passes it). Null, or the same offset at the start → the group is unchanged |
| `ShowFill` | `bool` | true | a confirmed booking card states the booking, not the seats left: start + duration only |
| `Address`, `AddressUrl` | `string?` | null | the «Адреса» row — text and the link target (the maps deep link, `StudioDirections.BuildAddressUrl`); both null → no row |
| `Price`, `PriceFree` | `RenderFragment?`, `bool` | null | the «Ціна» row; `PriceFree` takes the text-safe green |

## Consumers and what each does with the rest of its card

- `/s/{Slug}/book/{SlotId}` — directly under the title; no address row (the studio card's route link carries the place); the
  directions/badge line, then the description, follow the group (see that spec → *Directions and badge line*). The confirmed
  states pass `ShowFill="false"`.
- `/events/{SlotId}/book` — under the title; carries the «Адреса» row (the typed address, #6538), so the standalone place line is gone.
- `EventDetail` — inside the place block's text column, beside the thumbnail; no price.

`PublicClassCard` — the classes list, its month tap-day panel and the studio-home schedule — consumes it too (#6910): title, teacher and
description, then this group (with the price row), then «Записатися». The classes page's week row keeps its own compact line (it has no room
for label/value rows) but uses the same `PublicClassPrice` / `PublicClassCapacity` parts.

## Not in the component

The description, the studio card's directions link and the trial badge are each surface's own business; putting any of
them between two of these rows is the defect this component exists to prevent.
