# PublicClassCard — spec

| field | value |
|---|---|
| **Type** | `PublicClassCard` (with its two parts `PublicClassPrice` and `PublicClassCapacity`) |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/PublicClassCard.razor`, `PublicClassPrice.razor`, `PublicClassCapacity.razor` |
| **Canon** | [`../../pages/s/[Slug]/classes/spec.md`](../../pages/s/[Slug]/classes/spec.md) → *Card anatomy*, *Capacity / status states* |
| **Vocabulary** | *(read-only display primitive)* |
| **Mockup** | [`../../pages/s/[Slug]/classes/mockup.html`](../../pages/s/[Slug]/classes/mockup.html) — the card IS that mockup's card; the studio-home placement is in [`../../pages/s/[Slug]/mockup.html`](../../pages/s/[Slug]/mockup.html) |
| **Status** | **ratified** (#6825, owner 2026-10-02: «reuse components»); fact rows #6910 |

The classes-list card, extracted from `StudioClassesPage` unchanged in markup and class names (`cls-card*`) so the studio-home
«Розклад» draws the very same card instead of a free-text row. **It states its facts the way the booking card does (#6910):** title, the teacher, the description (classes page only — the
studio-home read carries none), then the shared `FlowEventFacts` group — **Початок · Тривалість · Записані · Ціна** as label-left /
value-right rows, the fill on one line (dots + «N з M», «Заповнено» in place of the dots once full) and the price last — and a footer
that is «Записатися» alone, at the right. A user moving from the list to the booking card sees the same event with the same facts in
the same order, not a differently-structured one. This replaces the compact focus-line shape (time left / price right, fill in the
footer) of #6749/#6825; the cover thumbnail and the card's own box are unchanged.

A **cancelled** card keeps the start and duration rows (struck with the card), drops the fill and price rows, and its footer says
«Скасовано»; a **started** one keeps start, duration and price, drops the fill row, and its footer says «Запис закрито». An individual
session (#6767) passes `Individual` to the group: the «Учасник» row with «Вільно»/«Зайнято», no dots, no ratio, and no book link once taken.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Slot` | `PublicClassSlot` (required) | the card's model; the studio-home builds it from `AvailableSlotDto` with `Status = Open` |
| `Slug` | `string` (required) | the book link `/s/{Slug}/book/{Slot.Id}` |
| `BookingOpen` | `bool` (default true) | #3745 — while the tenant is not accepting bookings no state renders a book link |

States (cancelled > started > full > filling-up ≤2 open > open), the individual-seat reading (#6767), the price rule («Безкоштовно» for
0 and for none; nothing on a cancelled card) and the 72px cover rule are defined in the classes spec and live in this component;
`PublicClassPrice` and `PublicClassCapacity` are also rendered by the classes page's week rows (compact fill).

## Consumers

`/s/{Slug}/classes` (agenda and the month tap-day panel; the week row keeps its own line but uses the same two parts) and the
studio-home **Розклад** region, which groups the cards under a studio-day label (the card carries the time, not the date).
