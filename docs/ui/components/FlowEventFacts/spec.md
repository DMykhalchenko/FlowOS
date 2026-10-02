# FlowEventFacts — spec

| field | value |
|---|---|
| **Type** | `FlowEventFacts` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowEventFacts.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6 (public event surfaces) · `../EventDetail/spec.md` (the order this component states once) |
| **Vocabulary** | *(read-only display primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | **ratified** (#6825, owner 2026-10-02) |

The one fact group of a public event card: **«Початок» / «Тривалість» / «Записані»** as three consecutive rows, so a visitor reads
when, how long and how full as one run of same-kind label/value rows. Extracted when the third surface needed the shape
(the booking card's own spec had named that trigger): the booking card, the studio-less booking card and `EventDetail`
consume it, and none keeps its own copy of the markup or CSS.

## Row shape

Every row is **label at the left** (11px, uppercase, `--sumi-3`) and **value at the right** (`justify-content: space-between`):

| Row | Label | Value |
|---|---|---|
| Start | «Початок» | the calendar date as a muted companion (`2 жовт.`, no weekday), the TIME as the value (`StudioTime.ToDisplay`) |
| Duration | «Тривалість» | «1 год (60 хв)», «1,5 год (90 хв)», under an hour just «45 хв»; «год», never «г» |
| Fill | «Записані» («Присутні» once a class is sealed) | `FlowFillDots` — six dots and «N з M», «Заповнено» in place of the dots once full — **on the same line as the label** |

The fill is **one row**, never the label above its value (owner, 2026-10-02: «Записані» + dots and «N з M» on one line directly
under «Тривалість»). **The price, when the surface carries one, sits at the right edge of the fill row** (20px/600; «Безкоштовно»
in `--take-ink`) — the owner's ruling (a): it stays where it was, at the right of the fill. The dots and ratio are right-aligned
against it, so the value column reads «fill · price». `EventDetail` passes no price (its price stays in its own section).

An **individual session** (#6767) replaces the fill with the label «Учасник» and one word (or, for the audience that already
sees the sign-up list, the participant's name) — no dots, no «N з M».

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `StartUtc`, `EndUtc` | `DateTimeOffset` (required) | — | the start row and, by their difference, the duration |
| `Booked`, `Capacity` | `int` | 0 | the fill; a sealed class passes its present count as `Booked` |
| `FillLabel` | `string?` | «Записані» | «Присутні» once sealed; also the indicator's `aria-label` lead |
| `Individual`, `IndividualText` | `bool`, `string?` | false | the single-seat reading above |
| `ShowFill` | `bool` | true | a confirmed booking card states the booking, not the seats left: start + duration only |
| `Price`, `PriceFree` | `RenderFragment?`, `bool` | null | the amount at the right of the fill row; `PriceFree` takes the text-safe green |

## Consumers and what each does with the rest of its card

- `/s/{Slug}/book/{SlotId}` — directly under the title; the description follows the group, then the directions link (see that
  spec → *Directions after the group*). The confirmed states pass `ShowFill="false"`.
- `/events/{SlotId}/book` — under the title; the place line follows the group.
- `EventDetail` — inside the place block's text column, beside the thumbnail; no price.

The classes list and the studio-home schedule are the **compact shape** (`PublicClassCard`) and do not use this component.

## Not in the component

The hall / place line, the description, the directions link and the trial badge are each surface's own business; putting any of
them between two of these rows is the defect this component exists to prevent.
