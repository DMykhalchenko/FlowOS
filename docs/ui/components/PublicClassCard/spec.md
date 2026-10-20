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

**Shape (#6926, owner review of prod 2026-10-02).** The card is a **column of two rows**, not a row of two columns. The head
row is the **photo, the title and the teacher** (and, optionally, the class blurb under the teacher's name, clamped to two
lines), on one level; the **facts group and the footer sit below it at the card's full width**. Before, the photo stood beside
the whole text column — facts included — and, vertically centred in a tall card, read as a small square lost beside a wall of
rows. The cover is now **96×72 (4:3)**, the proportion a class photograph is shot in, `object-fit: cover`, its box reserved
before the image resolves; a card with no image, and a cancelled one, still render no placeholder and reserve no column — the
head row is then the text alone.

**A cover that fails to load is a card with no image (#7381).** The reserved 96×72 box used to stay when the request failed (a missing
blob, a blocked or dropped request), and with `alt=""` it read as an empty beige tile — the opposite of «no image, no placeholder». The
`<img>` now carries `data-hide-on-error`; `js/app.js` (a delegated, capture-phase `error` listener plus one sweep for an image that failed
before the script ran — the public pages are static SSR with no circuit, and CSP forbids an inline `onerror`) marks the failed image
`data-load-failed`, and the card's CSS removes it, so the head row is the text alone, exactly as for a card that never had an image.

**The teacher's face (#6926).** The 24px circle beside the teacher's name is the *person's* photo (`FlowOSUser.AvatarRef`, #6749), and the
card only draws what its model carries (`TeacherAvatarRef`). The classes list fills it in `PublicScheduleClient.WithTeacherAvatarsAsync`;
the studio home had no such step and passed nothing, so every home card showed the generated initial next to a name whose face the
«Викладачі» region of the same page drew — the owner's «the photo did not load» on prod. The home now matches the slot's
`InstructorId` (carried on `AvailableSlotDto`) to the teachers it already holds and reuses that teacher's rendered face; a
teacher without a photo, and a slot with no instructor, keep the initial.

**Online class (#7178, DEC-163).** `PublicClassSlot.Format` is `InPerson` | `Online`. An online class has no hall, so the facts group gains a
«Місце» row reading «Онлайн» (`FlowEventFacts Online`) instead of leaving the card looking placeless; the booking card (`/s/{Slug}/book/{Id}`)
says the same. The book link is unchanged — it never depended on a hall. The meeting link does not travel to this surface at all (DEC-163 п.4):
only the format does; the link is for a confirmed participant.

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
0 and for none; nothing on a cancelled card) and the cover rule (96×72, #6926) are defined in the classes spec and live in this component;
`PublicClassPrice` and `PublicClassCapacity` are also rendered by the classes page's week rows (compact fill).

## Consumers

`/s/{Slug}/classes` (agenda and the month tap-day panel; the week row keeps its own line but uses the same two parts) and the
studio-home **Розклад** region, which groups the cards under a studio-day label (the card carries the time, not the date).
