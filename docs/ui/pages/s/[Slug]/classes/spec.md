# Studio public classes (`/s/{Slug}/classes`) — page spec

Board: `canvas/SpaceClasses.html`, `canvas/SpaceClassesFilter.html` (phone), `canvas/DeskSpaceClasses.html`, `canvas/DeskSpaceClassesMonth.html` (desktop), `canvas/SpaceSched.html` (the row) — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **#8390, 3/3 (boards `SpaceClasses`, `SpaceClassesFilter`, `DeskSpaceClasses`, `DeskSpaceClassesMonth`, ratified with #8793) — the page is the shared frame `PublicDeskFrame`
> at every width** (`AlsoPhone`): the studio's mark, eyebrow, name (the way back to `/s/{Slug}`) and «Поділитися» are the frame's head; below 48rem it is
> the phone page (no photo), from 48rem the two columns of `/s` (#13502: the photo is the one of `/s` — the first gallery photo, else the nearest class image, else the empty state). Under the head: «Найближчі заняття» and the address with the route link (D52-K35, #13780), the first-class chip, the filters and, from 1024px, the view switch «Тиждень · Місяць» on one hairline. **The map is under the days**, not above the
> filters. **The week slot is time, title and the seats as text** with a 3px bar in the capacity tone — no price, fill dots or button; the slot itself
> leads to the book route. **The month's cells are flat**: the number, one 4px bar per class, «ще N» after the third; the chosen day's number is an
> ink disc and its rows are the wide `PublicClassRow`. The first-class chip sits beside the period in the week and the month.
>
> **D52-K32, D52-K33 (#13763):** a class that has started is drawn in no view and counted by no filter; past days keep a pale number; «‹» is disabled in
> the current week and month. Below 1024px a day carries up to three dots instead of bars, the rows are 44px, «ще N» is not drawn and a week holding only the
> next month's days is left out. Under the chosen day: «Щоб записатися, натисніть ціну заняття.»; today with nothing left says so and offers «Найближче — … ›»;
> another month says to choose a day. A pressed day's panel is brought into view (`reveal.js` → `bringIntoView`).
> Every section below that draws the old header, the filter pills, the framed week cell with its price or the bordered month cell is superseded by these boards.

| field | value |
|---|---|
| **Route** | `/s/{Slug}/classes` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/StudioClassesPage.razor` (the head of the document, the map) over `src/Web/FlowOS.Web.UI/Components/Pages/Public/SpaceClassesView.razor` (what the visitor sees; the app draws it too, #14047) |
| **Layout** | LandingLayout |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile (public discovery surface) — NOT the authenticated feed/calendar (`/me/feed`, `/calendar`); no admin chrome, no `FlowDock`, no Radzen |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 · TRC-EVENT-CALENDAR-001 |
| **Blueprint** | [`../../../../blueprints/scheduling-wizard-and-event-calendar-blueprint.md`](../../../../blueprints/scheduling-wizard-and-event-calendar-blueprint.md) → *Part B* (#2846, epic #2845) |
| **Status** | spec-first pass for #2846 — **proposes** the calendar upgrade + the read contract it needs; supersedes the pre-#2846 "flat list, not a calendar projection" framing |

> **#8390 (owner 2026-10-27, team chat) — the agenda and the month tap-day panel draw moment rows, not cards.** Each class is one
> `PublicClassRow` (`docs/ui/components/PublicClassRow/spec.md`): time · title / teacher · the action pill, by `SpaceSched` and DEC-190 D1
> (no avatar). `PublicClassCard` is gone, and with it the cover thumbnail, the blurb and its expand toggle, the teacher face, the
> `FlowEventFacts` rows and the individual/online marks on this page; **every section below that describes the agenda card, its cover,
> description, fact rows, or its field order is superseded for the agenda by that spec.** `/classes` stays the indexable catalogue: the
> week and month views, the filters, the header with the address, the map, the calendar subscription and the horizon beyond seven days
> are kept, and the boards for the parts a board does not yet draw are a separate docs change.

## Purpose

A class of two disciplines answers to either of them in the discipline filter, and both are offered (#7669).


A studio's public, bookable-class listing — the tenant-scoped counterpart to the practitioner's `/p/{slug}` public profile (page-canon §6 "Content Hub: hosted pages" — studio side, `/s/{slug}`). This is the **discovery** surface: an anonymous visitor browses what is on and taps a class to book. Booking a specific class hands off to [`../book/[SlotId]/spec.md`](../book/[SlotId]/spec.md).

**#2846 (Blueprint Part B) upgrades it from a flat date-grouped list to a tenant-branded public discovery calendar** with three views — **agenda** («Список», the phone's first tab; D52-C14a), **week** (from 1024px), and **month** (day-cell density + tap-day → that day's agenda), **which the page opens on, with today chosen, at every width** (D52-K29). This does NOT touch the authenticated feed; it is the public/marketing surface only.

> **Supersedes** the earlier spec's note that this route "is explicitly listed as *not* expected to become a feed/calendar projection." That was true for the *authenticated feed* collapse; the blueprint's Part B ratifies the **public** calendar as a distinct, wanted discovery surface (epic #2845 AC 2).

## Domain grounding (verified against code 2026-07-17 — the blueprint's endpoint table is STALE)

The current read is an **in-process** client call (this is server-rendered Blazor — no HTTP round-trip, so no minimal-API endpoint is required for the page itself):

- `IPublicScheduleClient.GetPublicClassesAsync(Slug)` → `(StudioName, IReadOnlyList<AvailableSlotDto>)` — backed by `GetAvailableSlotsQuery`. **It returns only `available > 0` slots** (`GetAvailableSlotsHandler` drops anything with no spots), and `AvailableSlotDto(Id, Title, StartUtc, EndUtc, Capacity, Available)` carries **no booked-count and no status**.
- `GetSlotDetailAsync(Slug, slotId)` → `PublicSlotDetail`; `GetStudioNapProfileAsync(Slug)` → SEO/NAP only.
- The blueprint lists `GET /public/{tenantSlug}/calendar` / `/slots` as "implemented" — **they are not** (only `PublicBookingEndpoints` and `PublicContentEndpoints` exist). No HTTP endpoint is needed for this Blazor page; the reconciliation of that stale table is the sibling task (epic #2845 AC 1), not #2846.

### Read contract this feature must add (proposed — the reason #2846 is not frontend-only)

The required capacity states include **Full · join waitlist** and **Cancelled**, which the current `available > 0`-only read **structurally cannot express**. #2846 therefore adds a windowed, all-status public read:

- **New** `IPublicScheduleClient.GetPublicCalendarAsync(string slug, DateTimeOffset from, DateTimeOffset to, CancellationToken)` → `(string? StudioName, IReadOnlyList<PublicClassSlot> Slots)`.
- **New** projection DTO `PublicClassSlot(Guid Id, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Capacity, int BookedCount, PublicClassStatus Status, long? PriceKopecks)` (the price field added by #3391 — see *Price* below) where **`Status` is DOMAIN-only `{ Open, Cancelled }`** (mapped from `ScheduleSlot.Status`: `BookingOpen → Open`, `Cancelled → Cancelled`; `Draft` is never public). The backend hands over **facts** (capacity, booked count, cancelled-or-not); the **view derives** the display states — «Full» and «Filling up» are `Open` + `Available == 0` / `Available ≤ threshold`, never a backend status (confirmed with owner 2026-07-17).
- Backed by a **dedicated `GetPublicClassCalendarQuery(TenantId, from, to)`** (NOT a reuse of `GetCalendarProjectionQuery`, to avoid leaking tenant-internal fields) projecting only the public-safe fields over the tenant's **BookingOpen + Cancelled** slots in `[from,to)`; `BookedCount` = confirmed-booking count (the same mechanism `GetAvailableSlotsHandler` uses). Tenant-resolved by slug, cross-tenant access forbidden (blueprint §7). Read-only; no new domain events or invariants. No HTTP endpoint (the page is server-rendered Blazor) — defer that until an external consumer needs it.
- `Available = Capacity − BookedCount` is derived in the view, not stored; the legacy `available > 0` list (`GetPublicClassesAsync`) survives as the `/slots` list fallback for a non-calendar consumer.

## Capacity / status states (text + colour, never colour alone — component-canon §6 availability rule)

One derivation, shown identically in every view (agenda row, week row, month day-cell aggregate where applicable):

| State | Condition | Copy (key) | Tone | Bookable |
|---|---|---|---|---|
| **Spots left** | `Open`, `Available > threshold` | «N вільних місць» (`StudioClasses.SpotsAvailable`) | neutral `--sumi` | yes → `/s/{slug}/book/{id}` |
| **Filling up** | `Open`, `0 < Available ≤ threshold` | «Лишилось N» (`StudioClasses.SpotsLeftPlural/Singular`) | warm `--ouchre` | yes |
| **Full · join waitlist** | `Open`, `Available == 0` | «Немає місць · черга» (`StudioClasses.FullJoinWaitlist`) | warm `--ouchre-ink`/`--ouchre-lo` chip (#5595, superseding #3438/#2846 below) + waitlist affordance | waitlist → book route (waitlist branch owned by the booking doc) |
| **Cancelled** | `Cancelled` | — **not offered (#9201, owner report 2026-11-01):** `GetPublicClassCalendarHandler` leaves a cancelled class out, so no public schedule page or the embed widget receives it. The inert «Скасовано» card below is what the page draws if a cancelled slot is ever handed to it; the read no longer does. | — | — |
| **Started** | `Open`, `StartUtc <= now` | «Запис закрито» (`SlotStatus.BookingClosed` — the same key + copy as the host feed's `SlotsFeedSource`, so the two surfaces don't disagree about a slot that has already begun) | neutral `--sumi-2` (same as the default `.cls-spots` text) | no book link |

**Full · join waitlist is now warm, not neutral (#5595, owner ruling 2026-09-14).** #2846 originally chose `--sumi-2` deliberately — its own comment: *"«Full» reads as spent (no warm accent)"* — reasoning that a spent state shouldn't carry the same warm urgency as "filling up". The owner's 2026-09-13 walkthrough of `/s/demo-stand/classes` read the resulting mismatch against `FlowCard`'s product-side occupancy meter (which colours its own «Заповнено» full state with `--ouchre-ink`/`--ouchre-lo`) as a defect, not a feature: two readings of the same fact — a class is full — looked different depending on which surface reported it. This spec now requires the same warm chip tone `FlowCard` uses for its full state, so the two surfaces agree. The component divergence (dots-meter vs. text states, `page-canon.md`/this spec §*view* below) stands — only the **token** for the Full state changed.

**Started (#3747, narrowed by D52-K32).** The week and month windows begin before now, so the read still returns classes that have started; `LoadWindowAsync` leaves them out of every view, the filter's counts and the JSON-LD. The «Запис закрито» state above is what is left for a class that starts while the page is open: until the next load its row keeps no book link. Checked ahead of Full/Filling-up/Spots-left.

The `threshold` (currently the hardcoded `Available <= 2` magic number, flagged in the pre-#2846 Discrepancies and duplicated on the booking page) becomes a single named constant used by both views.

## Price (#3391 — added 2026-07-30)

A card states its price, in the same place in every view, before the visitor commits to opening the booking flow. Until #3391 the price existed **only** on the child route `/s/{slug}/book/{id}` (`PublicSlotDetail.PriceKopecks`), so an 888 ₴ class and a free class rendered as the same card with the same «Записатися» — the visitor discovered the cost one navigation later. `PublicClassSlot` now carries `long? PriceKopecks`, projected straight from `ScheduleSlot.PriceKopecks`.

| State | Condition | Copy (key) | Tone |
|---|---|---|---|
| **Priced** | `PriceKopecks > 0` | «888 ₴» — `PublicPriceDisplay.Format(k)`, the one public-surface money format (no resource key; trailing zeros dropped, hryvnia sign; thousands grouped and the sign joined to the number by non-breaking spaces, «1 200 ₴», as the boards draw it — #8437). NOT `Money.ToDisplay()` («888.00 UAH»), which is the internal/admin form. The same formatter now serves the booking page it links to, where the shape was written twice inline. | neutral `--sumi`, 13px semibold — deliberately one notch above the capacity line beside it (12px regular): the price is what decides whether the visitor reads on |
| **Free** | `PriceKopecks == 0` **or** `null` | «Безкоштовно» (`StudioClasses.Free`) | quiet `--sumi-2` — one step down the ink scale, not two. **The original reason is now stale, the choice is not:** this cell read *"`--sumi-3` measures 3.75:1 on the public dark paper, under AA"*, which was true of `--sumi-3` **before the ink ladder retuned it** (#3571). Re-measured 2026-08-06 against the shipped tokens in `radzen-theme.css`: `--sumi-3` is **5.75:1** on `--paper` #181712 and **4.53:1** on #e8ddc8 — AA in both, so it is no longer disqualified. `--sumi-2` stays because a price cell is not where to spend the thinnest passing ink, not because `--sumi-3` fails. |

**`null` and `0` are ONE state here, deliberately.** `BookingPaymentFlowResolver` keys off `PriceKopecks is > 0`, so a slot the host never priced is booked with no payment at all — it *is* free (#2981), and the studio's own unpriced-class nudge on `CreateSlotPage` says as much. The member-facing `EventDetail` (§ price row) hides the row when the value is `null`; a **public discovery** card must not, because on this surface the absence of a price reads as «I don't know yet whether this costs money», which is the one thing the card exists to settle. Absence-of-a-value used as a meaning is the same trap that produced #3416 — do not reintroduce it here.

Placement: on the card's footer line with the capacity state — price first (it decides whether the visitor reads on), capacity second, the book affordance last. A **Cancelled** card shows no price: it is inert, and there is nothing to buy.

The month day-cell aggregate shows density only, not price; the price appears in the tap-day agenda panel, which renders the same agenda card.

## Description (#5446)

A class's own description — authored by the studio on `CreateScheduleSlotCommand`/`UpdateScheduleSlotCommand` and already rendered on the member-facing event detail (`EventDetailClient`) — reaches this discovery card for the first time. Until now the public schedule showed a title, a time, a price and a seat count and nothing about what the class actually is or who it is for — measured on prod 2026-09-09 as the largest single content gap in the public funnel.

- **Read**: **new** `PublicClassSlot.Description` (`string?`, trailing optional — matching the `InstructorName`/`ImageUrl` precedent so no positional-record construction site breaks), projected straight from `ScheduleSlot.Description` by `GetPublicClassCalendarHandler`. No new query, no domain change: the aggregate already stores it.
- **Placement**: **agenda card only** (`.cls-card-desc`), between the teacher line and the footer line (price · capacity · book affordance) — the same row the teacher name occupies when present. **Not shown on the week row or the month day-cell aggregate**, consistent with those two views already omitting the teacher name; a visitor who wants the description reaches it via agenda directly, or via the month grid's tap-day drill, which renders the same agenda card.
- **Truncation**: clamped to **2 lines** (`-webkit-line-clamp: 2`, the same clamp `Profile.razor.css`'s bio line already uses — no new CSS pattern). A description longer than a **140-character** threshold (`DescriptionExcerptThreshold`, a named constant beside the existing `FillingUpThreshold`) gets a **«Показати більше» / «Показати менше»** inline toggle (`StudioClasses.ShowMore`/`StudioClasses.ShowLess`) that expands/collapses the same block in place — no navigation, no second copy of the text, no animation (static per Rule 0). A description at or under the threshold never shows the toggle, even if it happens to wrap past 2 lines at a narrow width: the gate is a length check, not a live layout measurement, since this is a static server-rendered page with no client-side measurement script.
- **Absent** (`null`, matching `ScheduleSlot.Description`'s own "null = no description" contract): renders **nothing** — no empty block, no placeholder copy. The same absence rule the *Price* section above states for `PriceKopecks`.
- **Plain text only.** Rendered as an ordinary Razor expression (`@slot.Description`), never wrapped in `MarkupString` — Blazor HTML-encodes interpolated text by default, so an author-supplied field carries no markup onto the page without extra code. No bespoke sanitizer is added or needed.

## Card field order (canonical, #5725)

Cover image, time, title, teacher, description and the price/capacity/book footer were each
specified independently above (§ Price, § Description, § Cover image) as they were added, but the
resulting *stacking order of the whole card* was never itself stated as a decision — which is
exactly the silence that let `pages/s/[Slug]/spec.md`'s Розклад region diverge (title before time,
no stated reason) without anyone having to contradict a rule. This section is that rule, and it is
the one order both this page's agenda card and the Розклад region converge on (see that spec's own
§5).

Top → bottom on the agenda card (left → right within the footer line) — **since #6910 items 2 and 6 are read through the
*Card anatomy* note: the time/duration, fill and price are the `FlowEventFacts` rows that follow the description, and the footer is the
book affordance alone:**

1. **Cover image** (§ Cover image) — a 96×72 (4:3) thumbnail leading the card's head row (photo · title · teacher, #6926), agenda card only. Purely visual;
   never competes with the text column for reading order.
2. **Time and price — the focus line** (#6749, owner review 2026-10-01): the start time **and the
   duration** on the left («18:00 · 1 год»), the price at the right edge of the same line. This is the
   card's first line and its two largest numbers, because they are the two facts a visitor decides on;
   the end time is not printed (the duration says the same thing in the unit people use). Time precedes the title deliberately. Within an already day-grouped agenda,
   time is the row's scan key ("a visitor reads down a day looking for a class **and a time**" —
   § Cover image, above), not mere context on the title; a title-first row would make the visitor
   re-scan past every class name to find the one at the right time.
3. **Title** — the class name.
4. **Teacher** (§ Views, #3635), when known — absent renders nothing. Since #6749 the line leads
   with the teacher's **face**: a 24px circular `FlowAvatar` (the person's photo, the initial when there
   is none) beside the name (circle = person, component-canon §6).
5. **Description** (§ Description, #5446), when present — agenda card only; never on the week row,
   month cell, or the Розклад region, all of which are compact previews this agenda exists to
   detail.
6. **Footer line** (#6749): the fill indicator → the book (or waitlist) affordance. The price **moved
   up** to the focus line (item 2); it is no longer on the footer (§ Price below keeps its states and
   copy, only its placement changed).

The list-level trial-offer line (§ Trial offer mark, #5594) sits **above** the whole schedule, not
inside any row's own order, and is unaffected by this section.

## Card anatomy after the owner review (#6749, 2026-10-01)

> **#6825 — the card is a shared component now (history: `PublicClassCard` and its spec were removed in #8390, the agenda is
> `PublicClassRow`).** The agenda card (and the month tap-day panel's) is `PublicClassCard`, with its price and capacity parts `PublicClassPrice` / `PublicClassCapacity`
> also rendered by the week row; the studio-home «Розклад» draws the same card (`pages/s/[Slug]/spec.md`). Markup and `cls-*`
> class names are unchanged. **This card already satisfies the ruling that the fill is dots + «N з M» on ONE line** (the
> footer; owner 2026-10-02 checked it against the new rule and keeps it) — it was the *compact* shape, while the booking cards and
> `EventDetail` use the full label/value rows (`FlowEventFacts`).
>
> **#6910 — one shape, not two.** The card now draws the booking card's own fact group: after the title, the teacher and the
> description it renders `FlowEventFacts` — **Початок · Тривалість · Записані · Ціна**, label left / value right, the fill on one line,
> the price last — and its footer is «Записатися» alone (right-aligned). The **focus line** (start · duration left, price right) and the
> footer fill described in *Card field order* and decisions 1–2 below are **superseded** for the agenda card and the month tap-day
> panel; the copy, the individual-session reading and the fill rules they state are unchanged, only their placement moved into the rows.
> The week cell keeps its compact line (table below). Cancelled: start and duration rows only, footer «Скасовано». Started: no fill row,
> footer «Запис закрито». Mockup: `./mockup.html` (the cards are the mockup's).

Owner review of `/s/demo-stand/classes`, same pass as #6745 (practitioner page rows) and #6746
(booking-page event card). The card is brought to the `EventDetail` language
([`EventDetail/spec.md`](../../../../components/EventDetail/spec.md) → *Place block*, *Fill*). Four
decisions, each answering one of the task's open questions:

**1. Time is start + duration; time and price lead.** The agenda card's first line is
`18:00 · 1 год` (start time in `--sumi`, 15px semibold; the duration muted `--sumi-2`, the very wording of
`EventDetail`'s duration row — `Detail.DurationMin` / `Detail.DurationHours`: «45 хв», «1 год (60 хв)»,
«1,5 год (90 хв)», never «г») with
the price flush right on the same line (`.cls-price`, 15px semibold, `--sumi`; «Безкоштовно» stays
`--sumi-2`). A cancelled card keeps the time line, struck as before, and shows no price. The start–end
range («18:00 – 19:00») is gone from every view.

**2. One fill reading everywhere: booked-of-capacity.** The page said free-of-capacity
(«Місць: 11 / 12»); `EventDetail`, `FlowCard` and (#6746) the booking page say booked-of-capacity
(«1 з 12»). **The reading is booked-of-capacity on every public surface** — a fact stated one way
cannot be one way here and the opposite one navigation later. #6746 settles the same question the
same way (`bk-dot` / `bk-cap-row`; agreed with that task 2026-10-01); it cites this paragraph and this
paragraph cites it.

The indicator is the **shared `FlowFillDots`** (`Components/Shared/FlowFillDots.razor`): six dots
(7px, `--sumi-4`, lit `--take`) followed by the exact ratio «N з M»; the lit count is
`ceil(6 × filled / capacity)` clamped to 1…5 (the first booking lights the first dot, the sixth never
lights before the class is full); a **full** class draws the «Заповнено» chip (`Feed.Full`,
`--ouchre-ink` on `--ouchre-lo` — the tone #5595 already ruled for this page's full state) and the
ratio, and no dots. The dots are the glanceable channel, the ratio the exact one (#3342); **both are
always present**. The component carries its own scoped CSS because `FlowCard`'s and `EventDetail`'s
are scoped to them (#5176). It exposes the whole fact in one `aria-label` («Записані: 1 з 12»).

**An individual session (#6767, TRC-INDIVIDUAL-001).** One seat has no «how full», so for a slot whose
`EventType` is `Individual` `FlowFillDots` is told (`Individual`) and draws **one word — «Індивідуальне»**
(`ffd-individual`, 11px/400, `--sumi`) — in place of the six dots and the ratio; once the seat is taken it
draws the «Заповнено» chip alone, **no ratio** («1 з 1» says nothing a chip does not). The book affordance beside it is
unchanged while the seat is free and **withheld once it is taken** (there is no waitlist to offer). **A by-invitation session is not on this page at all** — `GetPublicClassCalendarQuery`
drops it before the card exists, in every status, and the same holds for `/discover` and the public
practitioner page (`GetPublicOpenSlotsQuery`). **Mockup:** *Individual session* card in `./mockup.html`.

What this retires on this page: the «N вільних місць» / «Лишилось N» / «Немає місць · черга»
copy of the *Capacity / status states* table above — the dots, the ratio and the chip say the same
thing in one shape. The **Cancelled** and **Started** rows of that table are unchanged and keep their
text. A *Full* card keeps its book affordance (the booking route owns the waitlist branch — see
*Discrepancies*). The month day-cell line colours (§ *Views* → *Line colour*) keep deriving from the
same states and are untouched.

**3. The reduced forms — week cell and month tap-day panel.**

| Part | Agenda card | Week cell (~130px) | Month cell | Month tap-day panel |
|---|---|---|---|---|
| Time | start + duration | **start only** | — (density lines) | = agenda card |
| Price | focus line, right | one line, as today | — | = agenda card |
| Title | yes | yes | — | = agenda card |
| Fill | `FlowFillDots`, ratio | **`FlowFillDots`, ratio at 10px**; the chip when full | — | = agenda card |
| Teacher face | yes (24px) | **no** (as the teacher name was never shown here) | — | = agenda card |
| Cover | leading 96×72 | no | — | = agenda card |

The week cell keeps the two facts that decide (time, price) and the shared fill indicator, and drops
what needs width (duration, teacher, cover). The month's tap-day panel renders the **agenda** card, so
it needs no separate answer — it gets everything the list card has.

**4. Cover and teacher face do not compete.** They are different sizes, shapes and jobs: the **cover**
stays the leading 96×72 rounded-rectangle photograph (#6926) (a *place/class* picture, `object-fit: cover`); the
**teacher face** is a small 24px **circle** inline on the teacher line (a *person*, component-canon
§6) — the shared `FlowAvatar` with `CorePortion="1"`: below its icon threshold the avatar's default
core is 0.30 of the radius, a speck on which neither a photo nor an initial is legible (measured live
at 24px). The face is never promoted to a second large image, and a card with a cover and a face reads as
one picture plus a byline.

**Teacher face — the read.** `PublicClassSlot` gains a trailing-optional `TeacherAvatarRef`
(`string?` — the opaque media ref, composed into `/media/{ref}` at the render boundary like
`LogoRef`). It cannot be projected in the Scheduling module (the person's photo lives in the platform
`FlowOSUser.AvatarRef`, Web layer, `IPersonAvatarClient`), so `PublicScheduleClient.GetPublicCalendarAsync`
resolves it **once per window, in a batch**: the distinct `InstructorId`s → the roster entries'
`LinkedActorId` → one `IPersonAvatarClient.GetManyAsync`, and stamps the ref onto each slot. A teacher
with no linked actor, or no photo, resolves to `null` and the face falls back to the initial — never a
placeholder image, never a dead ref.

**The header mark is a squircle, not a circle.** The studio logo drawn as a circle was this page
drifting from canon: a *place* is a squircle (`/s/{Slug}`'s `.sh-mark`, `border-radius: 26%`, and
`EventDetail`'s studio row; component-canon §6 — squircle reads as place, circle as person). The 56px
`.cls-studio-avatar` is now `border-radius: 26%`, the uploaded logo fills it with `object-fit: cover`
(owner ruling #5498 — the same ruling `.sh-mark-img` follows; this page's older `contain` + 14%
padding is retired with the circle), and the initial fallback is drawn in the **same** squircle. Size
stays this page's own (56px against the front door's 96px). **Audit of other studio logos** (2026-10-01, #6749 — none left circular): the directory rows
(`PractitionerDirectoryPage`, `.pd-row-av--sq`, 33%), `PractitionerDetail`'s studios (`.prd-studio-logo`,
33%), the studio settings preview (`.ssb-logo-mark`, 26%), the front door (`.sh-mark`, 26%),
`EventDetail`'s studio row and the booking page after #6746 (`.bk-face-sq`, 26%) all draw the
squircle already. This page's header was the only circle.

**Trial badge.** Unchanged and already single: one line above the list (§ *Trial offer mark*), the same
single-badge rule #6745 moves `/p/{Slug}` to. Copy and placement are identical on the two pages
(«Перше заняття — 150 ₴», outlined pill, above the list/under the section heading).

## Trial offer mark (#4903, relocated to list level by #5594 / owner ruling 2026-09-14)

A studio may configure a first-class offer (`TenantTrialPolicy`, Payments module) — `Free` or
`Discounted`. Until #4903 nothing on any public surface said so; a visitor could only discover it by
opening the booking flow on a specific class (`EventDetail`/`BookingPage`'s own `.ev-trial-badge` /
`.bk-trial-badge`, which answer a **different** question — *is this specific viewer still eligible*,
requiring a client identity and per-discipline history this anonymous discovery card does not have).
This mark answers a strictly weaker, honest question instead: **does this tenant currently offer a
first-class deal at all** — a studio-level fact, not a per-visitor eligibility claim.

Read: `GetTrialClassPolicyQueryHandler.HandleAsync(new GetTrialClassPolicyQuery(TenantId))` →
`TrialClassPolicyResult(Enabled, Mode, DiscountedPriceKopecks)`, resolved once per page load (one
tenant, one policy) in the same fresh DI child scope `PublicScheduleClient.GetPublicCalendarAsync`
already opens (ADR-0014) — no new `ProjectReference` between Scheduling and Payments; the Web layer
composes the two reads, the query itself does not join them.

**Superseded placement (#4903 as shipped): one pill per priced card/row.** Owner walkthrough,
2026-09-13: the mark repeated on every card of a studio's schedule while never stating what the offer
actually cost, even though `TrialClassPolicyResult.DiscountedPriceKopecks` was already in hand at
render time (#5594). **Owner ruling, 2026-09-14:** «Бейдж выносится на уровень списка, одной строкой
над занятиями, с ценой из `TenantTrialPolicy` (`DiscountedPriceKopecks`), например «Перше заняття —
150 ₴». На карточке бейдж не дублируется.» — the offer is a fact about the **studio** (one policy, one
tenant), not about any individual class, and there is today no model in which it varies row to row; if
one is ever introduced, a per-row mark returns as the stated exception, not the rule.

| State | Condition | Copy (key) | Placement |
|---|---|---|---|
| **Trial offered, discounted** | tenant policy `Enabled`, Mode = `Discounted` | «Перше заняття — 150 ₴» (`StudioClasses.TrialOfferDiscountedPrice`, `{0}` = `PublicPriceDisplay.Format(DiscountedPriceKopecks)` — always present: `TenantTrialPolicy.Validate` refuses `Discounted` with no price) | One line above the schedule (agenda/week/month — the same fact regardless of which view or period the visitor is on), outlined pill, reusing `.bk-trial-badge`'s visual language (`--take` outline, `--take-ink` text, never filled) |
| **Trial offered, free** | tenant policy `Enabled`, Mode = `Free` | «Перше заняття безкоштовне» (`StudioClasses.TrialOfferFree`) | Same placement as above |
| **No mark** | policy not `Enabled` | — nothing rendered | — |

**No longer conditioned on any individual slot's price, status, or which view/period is showing.**
The old per-row table gated the mark on `PriceKopecks > 0` and hid it on a `Cancelled` card — both
were about **not restating a fact a specific row already showed** (a free row already says
«Безкоштовно»; a cancelled row has nothing to buy). Once the mark is not on a row at all, that
reasoning no longer applies: the line states a studio-wide policy, so it renders whenever the policy
is `Enabled`, independent of what happens to be bookable, cancelled, or in view at that moment —
paging to an empty week does not make the studio's trial offer stop existing. **Absence still reads
as "no information," never as "this studio charges for a trial"** — the same absence rule the page's
own Price section states for price itself (`#3416` trap): a tenant that never configured a policy
must not read as having refused one. **No per-discipline check.** `TenantTrialPolicy` carries no
discipline field — enforcement of the one-attempt-per-discipline rule stays exactly where it is today
(`Booking.cs:152`, unchanged) — so the line is the same regardless of which classes are on the page.

## Cover image (#5445)

`PublicClassSlot.ImageUrl` — the slot's own cover, else its hall's photo, else nothing
(`GetAvailableSlotsHandler.ImageUrl`, #3884) — has been on this projection since #3884 and reached
exactly one place: the page's `og:image`/`twitter:image`. So a link to this schedule shared into a
messenger rendered a photograph **the page itself did not contain**. Measured on prod 2026-09-09: not
one `img` element on any card, in any view.

**The agenda card carries it as a leading 96×72 (4:3) thumbnail in its head row, not a band (#6926; it was 72×72 beside the whole text column).** The size follows the
surface's job. This page is *scanned* — a visitor reads down a day looking for a class and a time —
and a full-width 16:9 band per row turns a six-class day into six screens, which costs the visitor
the side-by-side comparison the list exists to give them. The conversion surface one navigation later
([`../book/[SlotId]/spec.md`](../book/[SlotId]/spec.md) → *Component inventory*) is where the
photograph gets its full width, because there the visitor has already chosen and is deciding whether
to come. One projection field, two sizes, and the rule for which is which is the surface's job, not
the field's.

| State | Condition | Rendering |
|---|---|---|
| **Photo** | `ImageUrl is not null` **and** not `Cancelled` | leading 96×72 (4:3) thumbnail in the card's head row (beside title and teacher; the facts sit below at full width), `object-fit: cover` (a photograph, croppable — unlike the studio logo above, which is authored artwork and gets `contain`), 10px radius inside the card's 12px, `loading="lazy"` + `decoding="async"` |
| **None** | `ImageUrl is null` | **nothing** — no placeholder tile, no empty frame, no reserved column; the card renders exactly as it does today |
| **Cancelled** | `Status == Cancelled` | no image, whatever `ImageUrl` holds — the same inert-card rule that already drops the price |

**Absence is omission, not a placeholder**, and this deliberately disagrees with `EventDetail`'s hero
band (`.ev-hero-photo--empty`, #2095), which always renders and shows a placeholder tile when there
is no photo. That is right for one hero above the fold, where the band is a stable landmark whose
absence would move everything under it. It is wrong for a list: a studio that has uploaded nothing
would render a column of identical grey squares, and a page that looks broken is worse than a page
with no photography. Same shape of reasoning as the empty-week rule below — an absent thing is best
shown by not being there.

**A fixed box, so nothing moves.** The 96×72 is reserved by CSS before the image resolves, so a slow
photo cannot shift the title beside it — the rule `.cls-map`'s aspect box already follows for the
lazy embed.

**`alt=""` on both new surfaces, deliberately.** The class's title sits in text beside the thumbnail
here and directly under the band on the booking card, so an alt would restate it — and on an agenda
it restates it once per row, announcing «Обкладинка заняття» twenty times ahead of the twenty names
that actually differ. The image is adornment for a thing already named, which is the decorative case.
This page's own studio logo (#4086) is `alt=""` for exactly that reason. `EventDetail`'s hero keeps
its `Detail.CoverImageAlt` — arguably wrong on the same argument, but that surface is not in this
task's scope and is left alone rather than changed in passing.

**The week row and the month cell get no image**, and this is not an omission to be backfilled later:
a week column is ~1/7 of the viewport and a month cell is a density number: there is no size at which
a photograph is legible there, and a thumbnail small enough to fit would be decoration that pushes out
the price and the capacity state the canon requires those views to show identically. The month's
tap-day panel renders the **agenda** card, so it gets the thumbnail for free.

## Booking gate (#3745, owner ruling 2026-08-06)

Independent of any slot's own `ScheduleSlotStatus` (which this page already reads via
`PublicClassStatus.Open`/`Cancelled`), `Tenant.BookingOpensAtUtc` gates whether the studio accepts
**any** booking at all — null (default) means always open. `syntez` carries the gate until 28.08:
the storefront opens 15.08 with a schedule and no booking.

- **The schedule still renders in full** — every capacity state above, every view. The gate hides
  no data; it removes one affordance.
- **No card's `.cls-book-btn` renders** while gated, in every branch that would otherwise show it
  (Spots left / Filling up / Full · join waitlist) — a card reads as informational only. Cancelled
  stays inert exactly as it does today (nothing to gate there).
- **An honest line** — «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.»
  (`Schedule.SpaceAndBookingOpenAt`, studio-local date, sourced from the SAME field the gate itself
  reads) — appears once, near the schedule, not per-card: a per-card repeat of the same date would
  be noise the visitor has to filter. Names the space's own opening, not only booking's (#3763) —
  before this, the page said booking would open without ever saying the space itself was not open
  yet, which a visitor reading only the first half could misread as "the studio already exists,
  just wait to book."
- **Server refuses regardless of what this page shows.** `PublicScheduleClient.GetSlotDetailAsync`
  returns `null` (the same "nothing to book" contract a missing/suspended tenant already uses) for a
  gated tenant, so a stale cached page, a shared link, or a client that ignores this page's own state
  cannot reach a booking. See `../book/[SlotId]/spec.md` for the booking page's own required state.

## Map (#3518, TRC-GOOGLE-MAPS-002)

Below the studio header, a Google **Maps Embed API** iframe (`https://www.google.com/maps/embed/v1/place?key=…&q=<street>, <locality>`) shows the studio's location — a live map, not only the existing "View on Google Maps" GBP text-link (which stays, unchanged, as a separate affordance when a `GoogleBusinessProfileUrl` is configured).

- **Rendered only when both** the tenant has a usable `StreetAddress` **and** a platform Maps browser key (`GoogleMaps:BrowserApiKey`) is configured — the same clean-omission posture as the `LocalBusiness` `hasMap` JSON-LD field: no broken/empty embed, the section simply does not render. `AddressLocality` is appended to the query when present, but is not required on its own.
- **Key model**: a single **platform-owned**, HTTP-referrer-restricted browser key (owner ruling #3517, `docs/architecture/google-integration-blueprint.md` → *Maps Platform Key Posture*) — never a per-tenant key. The key is read server-side from config and interpolated into the iframe `src`; the CSP `frame-src` directive allow-lists `https://www.google.com` only when the key is configured (`SecurityHeadersMiddleware`).
- **Never blocks or slows the page**: `loading="lazy"` (native browser lazy-load, no custom JS) and a fixed-dimension box (`.cls-map`) so the layout holds its slot before the iframe paints — no reflow.
- **Compact by design (#5506, 2026-09-10) — a glance, not a hero.** The box is a fixed **160px height**, not the `16/9`-aspect-ratio box this section originally specified, and the height is independent of the shell's own width at every breakpoint — including the 900px week/month shell (§ Views) — so the map cannot grow taller merely because the page grew wider. This corrects a measured owner report: at a 1109px desktop viewport the previous `16/9`-in-a-480px-shell box rendered ~276px tall, over a third of the visible viewport, ahead of the discipline filter and every class. The map keeps its confirmation-at-a-glance job — it is not removed, and the degrade posture below is unaffected — while yielding vertical priority to the schedule this page exists to show. The Directions deep-link (§ Directions, below) already owns navigation with a stronger action (hands off to the visitor's own Maps app, no key required); the map does not need to duplicate that job to earn its place.
- **Degrade posture (revised #4518, 2026-08-27 — supersedes the 2026-08-02 "accept it" ruling below):** an iframe embed still has no script `onerror` to hook (unlike the Maps JS API), so the check has to happen **server-side** — but it is no longer presence-only, and it is never awaited on the render path (caught in review: an inline `await` here would have made every visitor's page load depend on a live round-trip to google.com, exactly what "never blocks or slows the page" above forbids). `GoogleMapsEmbedKeyProbe` (`src/Web/FlowOS.Web/Maps/`) is stale-while-revalidate: `IsUsable(key, referer)` always returns immediately from its in-process cache (optimistically "usable" before any probe has ever run) and, only when that cache is stale, fires a background probe that updates it for the *next* render — it never makes the caller wait. The probe itself makes the SAME embed request the page would render, with the SAME Referer a browser on this origin sends, and caches the verdict (10 min when usable, 1 min when refused — asymmetric so a fix becomes visible quickly). `StudioClassesPage` consults it in `OnParametersSetAsync`, alongside the existing key+address presence check, before rendering the `<iframe>`. An **unconfigured** key or missing address still cleanly omits the section, unchanged. One consequence of "immediate, from cache": the very first request after the key starts failing (or after process start) can still render one broken embed before the background probe's first result lands — a one-time, self-correcting flash, traded deliberately against never blocking any visitor on a Google round-trip.

  What a *wrong* key actually looks like was verified live, not assumed (#4517): Google renders its own text — *"Google Maps Platform rejected your request. The provided API key is invalid."* — inside the iframe, on the public page, and the embedding page can neither read it nor be notified (cross-origin) *at render time* — which is exactly why the probe checks it out-of-band instead. Rather than matching that one English sentence (fragile against a differently-worded rejection — a rate limit, a future wording change), the probe checks response **size**: #4517's own repro measured a rejection at 77 bytes regardless of reason, while a working embed returns the full Maps bootstrap HTML shell — several KB. A body shorter than the threshold is treated as refused, whatever it says.

  ~~**Owner ruling (2026-08-02, #3518): accept it** ... revisit only if a rate-limit (not a bad key) is ever observed in the wild.~~ **Superseded (#4518):** a bad key *did* reach production (#4517 — a fresh key mid-propagation), which the 2026-08-02 ruling explicitly said would not need a revisit. The server-side-probe option that ruling considered and set aside stays zero-JS on the client and needs no CSP change — it was rejected there only in favor of doing nothing, not in favor of the JS-API/`gm_authFailure` alternative (which is still not used, and still would cost a script tag + widened `script-src`).

## Directions (#3522, TRC-GOOGLE-MAPS-005)

A **«Прокласти маршрут»** affordance beside the address in the studio header, deep-linking to
`https://www.google.com/maps/dir/?api=1&destination=<street>, <locality>`. On a phone the OS hands
that URL to the installed Maps app; on desktop it opens Maps in a new tab. It is a plain `<a>` —
**no Directions API call, no key, no script, and therefore no CSP change**, since a navigation is
neither a `fetch` nor a frame.

- **Option (a), and the open question in the issue is closed by #3517, not by preference.** The AC
  offered (a) a deep link or (b) an in-app Directions API route/ETA, and asked not to decide
  silently. `google-integration-blueprint.md` → *Maps Platform Key Posture* states outright that the
  client-side Get-directions deep link **needs no API key at all**, while Directions is server-side,
  IP-restricted, and billed against a platform key — which DEC-074 then declined to buy. So (b) is
  not merely heavier, it has no key to run on. (a) also matches the GBP deep-link pattern already
  shipped in #741.
- **It hangs off the address, NOT off the map, and that placement is the whole point.** The map
  renders only when a platform Maps key is configured, and that key is configured **nowhere** — so a
  directions action nested in or under the map would be invisible in every environment while looking
  shipped. The two features share a data dependency (a usable address) and nothing else; the map's
  extra dependency is the key, and directions must not inherit it.
- **Presence rule**: rendered when `StreetAddress` is non-empty; `AddressLocality` is appended to the
  destination when present but is not required on its own — the same address half as the map's rule,
  with the key half dropped. When there is no usable address the action is **omitted, not disabled
  and not left as a dead link** (AC 3): an affordance that opens Maps pointed at nothing is worse
  than no affordance, because the user has already left the page to find out.
- **Destination is the address text, not the coordinates**, even though `Tenant` now carries
  `GeoCoordinates` (#3532). Coordinates are more precise; an address is more *correct* to arrive at,
  because Maps shows a named destination the traveller can recognise and verify, while a raw
  `lat,lng` shows an unlabelled pin. Since #3529 the stored address is itself a geocoder-canonical
  string the owner picked from suggestions, so the precision gap is small. Revisit if a studio is
  ever mis-routed in practice, or once #3521 makes coordinates universal — this is a deliberate
  trade recorded here, not an oversight.
- **Secondary by construction.** The page's primary action stays booking a class; directions is a
  quiet text-link in the identity block (13px, 14px from 768px, `--take` via the global
  anchor rule), never a button and never competing with a card's book affordance.
- **No geolocation.** The link carries a destination and no origin, so Maps asks the user's own app
  for "from where" — the browser is never asked for a location permission on this page. Distance-
  from-you is a different feature and belongs to #3521.

The same affordance, same presence rule and same destination construction appear on the booking page
(`/s/{Slug}/book/{SlotId}` → its spec's *Directions* section) so a visitor on the confirm step does
not have to navigate back to find where they are going.

## Calendar subscription (#5456)

Until now the studio's own iCal feed (`docs/architecture/domain/integrations/ical-feed-blueprint.md`
§ *Feed ownership*) was reachable only from the authenticated Settings surface — a visitor to this
page, who is exactly who wants the timetable in their own calendar app, had no route to it. Measured
on prod 2026-09-09: no calendar subscription of any kind on the public schedule.

- **No new feed type, no new URL.** This surfaces the *same* Studio feed (`TenantId`-scoped, opaque
  `feedToken`, `/feeds/ical/{token}.ics`) the Settings body already manages — see the blueprint's own
  new § *Public surfacing on the studio discovery page* for the privacy reasoning (a studio is not an
  actor, ADR-0016, so this token identifies no person) and the read-only enforcement.
- **Read**: `IPublicScheduleClient.GetStudioFeedSubscribeUrlAsync(slug, webhookBaseUrl, ct)` → `string?`
  — the full subscribe URL when the studio has enabled its feed, else `null`. No new query root: it
  resolves the tenant the same way every other read on this page does, then reads
  `GetTenantFeedTokenForActorHandler` (Integrations module) — the same handler the Settings body reads,
  never the mutating Enable/Regenerate/Disable siblings, which this client does not reference at all.
- **Presence — clean omission**, the same posture as the Map, Directions and Trial-mark sections above:
  no affordance, no "enable this" prompt, when the studio has not turned its feed on in Settings. This
  page never provisions a token on an anonymous visitor's behalf; enabling stays a Host-only action.
- **Placement** (D52-K35, #13780): under the schedule, in the quiet row of `CatalogueMoreLine` beside
  «Ще йога у Києві ›» (13px, `--sumi-2`, 44px high), never a button. Present in every view. The head
  keeps one link, «Прокласти маршрут»; «Переглянути на Google Maps ›» stands under the map, or in the
  quiet row when no map is drawn. With none of these links the row and its thin line are not drawn.
- **No personal token or actor identifier ever reaches this page.** The read returns only the studio's
  own `TenantId`-scoped token already resolved server-side into a URL; no token value, actor id, or
  practitioner-scoped feed is ever passed to or rendered by this component.

## Views (component inventory)

- **Agenda** (below 1024px, the tab «Список» of «Список · Місяць»; always in the HTML; **not offered from 1024px**, D52-C14a/#10107; and the fallback if week/month can't render) — the existing flat, day-grouped chronological list, upgraded to the four capacity states above and a real loading skeleton. Studio header (avatar-initials + name + subtitle + optional GBP link) unchanged, followed by the map (above) when applicable. Each slot is a `cls-card`: an optional leading cover thumbnail (§ *Cover image*) beside a text column of time range · title · teacher (#3635) · footer line (price · capacity state · book/waitlist affordance) — inert and imageless when cancelled.
- **Week** (from 1024px, the switch's «Тиждень») — seven day-columns across the current week, each listing its slots as compact rows carrying the same capacity state; prev/next week paging. Below 1024px the **agenda** shows instead (CSS, never `if(IsMobile)`).
- **Month** — a day-cell grid (same §5 month-grid law as `FlowCalendar`: rounded cells, fixed day number, up to N stacked event lines + `+N` overflow) showing per-day **density**; **tapping a day → that day's agenda** (in-place panel, the same drill the admin calendar uses). **The page opens here** (D52-K29, owner 29.12): the month that holds today has today chosen, its classes under the grid, or «На цей день занять немає»; another month waits for a press. Drawn at every width.
  - **Line colour (#5592).** `FlowCalendar`'s own lines colour by feed **kind** (розклад/оплата/учні, §5) — a distinction this page has no use for, since every item here is a class. Instead each line colours by the **same capacity-state precedence the agenda/week rows already render as text** (Cancelled → Started → Full → Filling up → Spots left, § *Capacity / status states*): `--take` (open), `--ouchre-ink` (filling up), `--sumi-3` (full/started, plus cancelled at `.6` opacity) — reusing the tones those rows already use rather than a fifth palette. `MonthMaxLines = 3`, fixed (not FlowCalendar's DesktopMaxLines/MobileMaxLines 5/3 responsive split): `.cls-month-cell` is a much smaller square than FlowCalendar's 56px admin cell, in a fixed 7-column grid at every width, so one conservative cap is used instead of a breakpoint. The `+N` overflow reuses `Calendar.MoreEvents` (already in `PublicResource`, the same string FlowCalendar's own admin grid shows) rather than a new key. The lines are `aria-hidden`; the exact count stays screen-reader-visible via the cell button's own `aria-label` (`StudioClasses.MonthDayCount`).
- **View switcher** — a `FlowSegmented` of two items (Тиждень · Місяць), from 1024px only; below it there is no switch and the agenda is the page (D52-C14a, owner 11.11, #10107). No dock (public surface).
- **Empty schedule → the studio, not the platform root (#3720)** — when the agenda has no classes, the
  empty state's action leads to **`/s/{Slug}`** («До сторінки студії»), not to `/`. It led to `/` until
  #3720, which walked a visitor who came *for this studio* out of it entirely — and on an empty page it
  was the **only visible way onward**, since the header's name-link carries no decoration at rest. The
  *studio-not-found* branch keeps `/`, correctly: there is no studio there to return to.
- **An empty WEEK or MONTH says so too (#3667).** The bullet above was implemented in the agenda only, so until #3667 an empty week rendered seven columns of `aria-hidden` middots and an empty month a grid of disabled cells — **no message in either**, on the two views a desktop visitor lands on by default. The *Required states* table below already asked for "a friendly empty message plus the one relevant next action" without qualifying it by view; the code answered it in one view of three. That is the exact cost the state exists to prevent: an empty stand is indistinguishable from broken booking, and whoever came to check goes hunting for a defect that does not exist (measured on staging 2026-08-06 — five slots, all in the past — which is what raised #3667). So a period holding zero classes replaces its **grid** with the same `.cls-empty` block, keeping `.cls-period-nav` above it:
  - The **message is period-scoped**, not the agenda's: an empty week means "not *this* week", not "no classes at all", and `StudioClasses.Empty` («Найближчих занять не заплановано») would be a false statement about a studio whose next class is eight days out. Own keys: `StudioClasses.WeekEmpty` / `StudioClasses.MonthEmpty`.
  - **Paging stays**, and it is the primary way onward here — the class the visitor wants may be one press of *next* away. The studio link is offered second, as in the agenda.
  - The grid is **replaced, not annotated**: a message beside a full grid of empty cells reads as "the classes are in there somewhere". Nothing is lost by removing it — every month cell is already `disabled` when its count is zero, and the period label above names the week/month the grid would have named.
- **The header mark carries the studio's own logo when it has one (#4086).** `.cls-studio-avatar` — the
  56px `--take-dark` disc showing the studio's initial — becomes the **fallback**, not the only
  rendering: with `Tenant.LogoRef` set, the same slot holds the studio's uploaded mark, served
  `/media/{ref}`, masked to the circle (**squircle since #6749 — see § *Card anatomy*; the circle/`contain` wording of this bullet is superseded**), `object-fit: contain` on a transparent ground (a logo is
  authored artwork with its own margins — `cover` would crop the mark; see `pages/s/[Slug]/spec.md`
  → *The studio mark* for the full rule, which this page follows rather than restates). **The size and
  shape stay this page's own** — 56px, circular — against the front door's 96px squircle: one asset,
  two masks, because a compact header row and a centred hero are not the same slot. Nothing else
  about the header changes: same size, same position, and the **name beside it keeps the `/s/{Slug}`
  link** from #3720 — the mark itself stays `aria-hidden` and unlinked, as the initial disc already is.
  A studio with no logo renders exactly what it renders today.
- **Back to the front door (#3720)** — the studio header's name is a **link to `/s/{Slug}`**, the same back-edge the hosted-content routes carry in their own header slot. This page is a *child* of the front door in every sense except the one that matters to a visitor: it can be arrived at directly (an old Instagram link, a search result, a shared schedule), and until #3720 its only links were `/` and `/practitioners` — from a studio's schedule there was no way to the studio. `Slug` is already a route parameter; the link needs no new read, and the header's layout does not change.

**Reuse decision — RESOLVED (S3, #2846, 2026-07-22): bespoke public week/month grids, NOT `FlowCalendar` reuse.** The spec's rule was "prefer reuse *if the adapter is clean*" — verified at implementation, it is not:
- **The four public capacity states can't live in `FlowCalendar`'s cells.** `FlowCalendar<TItem : IEventFeedItem>` renders a hardcoded `FlowCard` per event with **no item-render-template seam**, and `FlowCard` shows member-facing capacity *dots* + a «Заброньовано» booked label (keyed on `BookingId`), colouring lines by `FeedItemKind`. The canon requires «Spots left / Filling up / Full · join waitlist / Cancelled» as **text + colour shown identically in every view (incl. the week row)** — which `FlowCard` structurally cannot express. Reuse would mean forking `FlowCard`'s render body.
- **Auth coupling would need stubbing.** `FlowCalendar`'s day-panel assist row branches on `CalendarRole` and navigates a Consumer to `/discover` (an app-internal route, not a public surface); its select path assumes an authenticated actor. A public adapter would carry these dead paths.
- **The §5 grid-law is the only thing worth reusing, and it's bounded.** The month-grid law (12px rounded cells, fixed day-number, 3/5-line breakpoint + «+N» overflow) lives only inside `FlowCalendar.razor`+`.razor.css`, not an extractable mixin — but it is a small, well-specified CSS body to copy into a public grid, cheaper than forking the member-facing card **and** stubbing the auth paths.

So S3 builds bespoke public `week`/`month` grids that reuse the **S2 agenda card + its capacity-state derivation** (one shared `CapacityState` helper so agenda row, week row and month tap-day panel show the states identically) and copy only the §5 month-grid CSS law. The 2-way view switcher is a page-owned `FlowSegmented` (`Тиждень · Місяць`) — **not** `FlowCalendar`'s internal 2-way toggle. Responsive collapse to agenda below 1024px is CSS-only (never `if(IsMobile)`): the agenda AND the active grid are both in the DOM and a media query shows one — the server does not know the viewport, and the agenda stays in the HTML for a crawler (#9977) whatever is visible; the switcher is hidden below 1024px. The first load of a studio fetches the week and the agenda's 30 days in one read; the list and the JSON-LD speak only of classes that have not started. Select/tap deep-links to `/s/{Slug}/book/{SlotId}`; cancelled cells are inert.

## A link that opens the month (#13364)

`/s/{Slug}/classes?view=month` opens the month view and `?view=week` the week (below 1024px the list); any other value, or none, is the month (D52-K29). `&month=2026-01` names the month: it is read as `yyyy-MM`, a month before the current one opens the current one, a month further than twelve months ahead opens the twelfth, a malformed one is ignored. A month under `view=week` is ignored. The two keys are read into the page's view and anchor only: no other query key (`utm_*`, anything unknown) reaches the filters, the JSON-LD or a card's book link, and the canonical address stays `/s/{Slug}/classes`. A month that the list's 30 days do not touch is read in a second window, so the list is never empty because of the link. The phone's month grid (board `SpaceClassesMonth`) is a later layer of the same issue.

## Filters (#5454)

A studio's schedule is filed by teacher, discipline and hall from the day it has more than one of
each — filed as real but not urgent for the reference tenant (one teacher, one discipline), which is
exactly why it costs nothing today and starts mattering at the second teacher.

**1. What can be filtered — all three, no domain change.** `ScheduleSlot` already carries
`Discipline` (`string?`) and `HallId` (`HallId?`); `Hall.Name` is already resolved inside
`GetPublicClassCalendarHandler` for the cover-image fallback (`photoUrlsByHallId`). Both are a
straight, trailing-optional projection addition to `PublicClassSlot` — the same shape #5446
(`Description`) already used, not a new query and not a domain change:

- **New** `PublicClassSlot.InstructorId` (`Guid?`) alongside the existing `InstructorName` — a
  filter needs a stable key, and two instructors sharing a display name would otherwise merge under
  one filter chip. Sourced from `slot.InstructorId?.Value`, the same value `InstructorName` is
  already keyed by.
- **New** `PublicClassSlot.Discipline` (`string?`) — the taxonomy **slug**, straight off
  `slot.Discipline`. Display label resolved at render time via `IDisciplineTaxonomyReader` (already
  used by `DisciplineMultiSelect`/settings; `BuildingBlocks`, no new module reference) —
  `NameUk ?? Name` — never the raw slug shown to a visitor.
- **New** `PublicClassSlot.HallName` (`string?`) — resolved from the same `hallNamesById` dict
  pattern as `photoUrlsByHallId` (add a name dict beside the existing photo one in
  `GetPublicClassCalendarHandler`, one extra `.ToDictionary` over the same `tenantHalls` read — no
  new repository call).

No filter is added for anything not already true of `ScheduleSlot` — this stays within the domain as
it exists.

**2. Filter control — one row of chips** (D52-K27, boards `SpaceClassesFilter`, `SpaceClassesFiltered`, `DeskSpaceClassesFilter`;
component `ClassFilterChips`). «Викладач · Дисципліна · Кімната», each a single choice, combined by AND. At rest a chip names the
facet; chosen, it carries the value on green, and «Скинути» stands after the row while anything is chosen. A press opens the values:
below 1024px the shared `FlowSheet` with the facet as its title, from 1024px the same sheet as a 330px panel under the chip, without a
title. The values are the distinct ones of the loaded window, «Усі» first, and each carries the number of classes it leaves **given
the other chips**, in the days of the visible view (the list its 30 days, a grid its week or month). The server does not know the
width, so both counts are in the sheet and CSS shows one. A value that leaves none is pale and does not press. A dimension with one
value draws no chip unless it is the chosen one.

- **Placement, all views**: the filter row sits directly under the studio header (below the map/
  directions block when present, above `.cls-period-nav`/the view switcher) — one row, present in
  **every** view including agenda-on-mobile. Unlike the `FlowSegmented` view switcher (desktop-only,
  §*Views*), filters are not hidden on mobile: the mobile-only agenda default is exactly the surface
  where a second-teacher schedule needs narrowing most.
- **Overflow**: below 1024px the row scrolls sideways under a fade at its right edge when it does not fit; «Скинути» stays in sight beside it. From 1024px the chips wrap instead, because the opened panel hangs below the row and a scroll box would cut it; below 1366px the panel starts at the row's edge, so it never leaves the narrow column's side of the screen.
- **Values are pressed keys** (`aria-pressed`) in a named group, not radios: each is its own Tab stop and there are no arrow keys to promise.
- **Desktop**: the row shares the toolbar with the switcher.
- **Interaction with the view switcher**: independent controls, same row-group visually adjacent but
  not coupled — switching Agenda ⇄ Week ⇄ Month preserves the active filter selection.
- **Interaction with period nav**: filters are orthogonal to period navigation. Prev/next
  week/month (and the agenda's own rolling window) change *which slots are loaded*; the active
  filter then narrows *which of those* render. Changing period never resets an active filter, not even when the new
  period has nobody of that name: the chip keeps its label (D52-K27); and
  changing a filter never resets period position.

**3. State: component-local, not the URL query string.** This matches the page's own existing
precedent — the agenda/week/month view switcher is already `@code`-local state, not
`SupplyParameterFromQuery` — and it structurally removes the leak this task's DoD forbids (filter
state must never reach `/s/{Slug}/book/{SlotId}` or the JSON-LD `ServiceList`) rather than relying on
a rule to strip query params from those two call sites every time. Concretely:
`GetPublicClassCalendarAsync` is always called for the **full, unfiltered** window (exactly as
today); filtering is a client-side `Where` applied only to what the three view components render;
the `ServiceList` builder (§*Behaviour* step 4) reads the same unfiltered list it already does today
and is untouched by this feature; every card's book link is built from `slot.Id` alone, carrying no
filter state by construction. A shareable "link to a teacher's classes" would need query-string state
instead and is left as a follow-up, not bundled into this task.

**4. "Matches nothing" says it is the filter** (board `SpaceClassesFilterEmpty`). Where the period has classes and the filter hides
them all, the page says «За цим фільтром занять немає.» with the key «Скинути фільтр», in the list, the week and the month. A period
with no classes at all keeps its own words and the way back to the space, though a filter is on.

- A filter narrowing a **week or month grid** to fewer, but not zero, matching days behaves exactly
  as an ordinary sparse period does today — a day column/cell with no matching slots renders empty
  by the existing per-day/per-cell rule; only the *whole-period-empty* case is messaged, per the
  existing §*Views* rule.

**5. New read-model fields (summary).** `PublicClassSlot` gains three trailing-optional fields —
`InstructorId` (`Guid?`), `Discipline` (`string?`), `HallName` (`string?`) — sourced entirely from
data `GetPublicClassCalendarHandler` already reads or one dictionary-lookup away from data it already
reads (`_halls`, already injected). No new query, no new domain member, no cross-module reference.

## Behaviour

1. Resolve studio by `Slug`; `null` name → not-found branch (unchanged).
2. Load the window via the new `GetPublicCalendarAsync` (default window: the current week for week-view, the current month for month-view, next ~30 days for agenda). Group agenda by **studio** day, ascending; "Today"/"Tomorrow" special-casing, else weekday + date.
   - **One clock, and it is the studio's** (#5253). *Which day is today*, the week and month the grid opens on, and the day a slot is filed under are all read through `StudioTime` — never through the server process's clock. The two are not the same: the app container has no `TZ` set, so its process runs in UTC while the studio is Kyiv, and from 21:00 studio time until UTC midnight they name different DATES — on the Sunday-to-Monday roll, different WEEKS. This was said as "local day", which reads as agreement and is not one: the previous implementation grouped slots in studio time and anchored the grid on the process day, so for those hours the week view opened on a week its own slots were not in and rendered no columns at all.
3. Each slot shows time range · title · price · capacity state (above). Bookable states link to `/s/{Slug}/book/{slotId}`; cancelled is inert and priceless. While the tenant's booking gate (#3745, above) is closed, no state links — the schedule stays informational.
4. Rich SEO head unchanged (meta/OG/Twitter/canonical + JSON-LD `LocalBusiness`, `BreadcrumbList`, `ServiceList`), sourced from the visible slots. The title and `og:title` are `Розклад занять: {Name} · {district}, {city} — FlowOS` (#10315, baseline §4.5); the breadcrumb keeps the short «{Name} — Заняття». The `ServiceList` carries each offering's **price** (#3963, *Discrepancies* below) from the same projection field the card shows, and — like the card — omits a **cancelled** slot entirely: it is inert, there is nothing to buy, and a price a visitor cannot see is exactly the markup a validator is meant to catch. A window with nothing but cancelled classes emits no `ServiceList` at all, rather than an empty `ItemList` claiming the studio offers nothing.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | **A real skeleton** matching the active view's layout (copy `PublicContentPage`'s `pub-content-skeleton` pattern) — fixes the pre-#2846 plain-text "Loading…" gap. |
| empty data | Studio resolves, zero slots in the window → a friendly empty message **plus the one relevant next action** (e.g. jump to the next window that has classes, or the studio's public profile) — fixes the pre-#2846 actionless-empty gap. |
| not found | Slug doesn't resolve → dedicated not-found branch + link home. **#3719 — also answers HTTP 404**, resolved by `PublicSurfaceExistenceMiddleware` before the request reaches this page (see `pages/s/[Slug]/spec.md` → *Required states* for the full mechanism and why two page-local attempts failed). |
| all-cancelled window | Cancelled slots still render (inert, struck) — the window is not "empty", it shows what was planned and won't happen. |
| booking gate closed (#3745) | Schedule renders in full; no card's book affordance renders; one honest «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.» line appears near the schedule (#3763). Distinct from *all-cancelled* — the classes ARE open, only the tenant-level acceptance gate is not. |

No mutation states — booking happens on the child route.

## Test plan (Component; no `RequiresContainer`)

- Agenda/week/month render from the public calendar projection (fed a fake `IPublicScheduleClient`).
- Each capacity state (Spots left / Filling up / Full · join waitlist / Cancelled) renders as text + colour; cancelled card is inert (no book link).
- Month density lines (#5592): a day cell with more than `MonthMaxLines` slots renders exactly `MonthMaxLines` `.cls-month-line` elements plus one `.cls-month-more`; a cell with `MonthMaxLines` or fewer renders that many lines and no overflow mark; each line's tone class matches the same capacity-state precedence the agenda/week rows render as text for that slot (a cancelled slot → `--cancelled`, a started one → `--closed`, `Available == 0` → `--full`, `Available <= FillingUpThreshold` → `--urgent`, else `--open`); the lines container and its children are `aria-hidden`, and the cell button's own `aria-label` still carries the exact count.
- Price (#3391): a priced slot renders its formatted amount on the agenda card AND the week row; `PriceKopecks == 0` and `PriceKopecks == null` both render «Безкоштовно»; a cancelled slot renders no price. The projection carries the price through from `ScheduleSlot.PriceKopecks` (a query-level test, since the page cannot show what the read does not return).
- Structured data (#3963): the `ServiceList` in the head carries `Offer.price` + `priceCurrency: UAH` for a priced class and `0.00` for a free one; a repeated title collapses to one `Service`, and one split across two prices becomes an `AggregateOffer` spanning both; a cancelled slot appears nowhere in it, and an all-cancelled window emits no `ServiceList`. The price is invariant-formatted under a comma-decimal culture (a schema-level test, since the page renders identically either way).
- Cover image (#5445): an agenda card whose slot carries `ImageUrl` renders one `img` pointing at it; a slot with `ImageUrl == null` renders **no** `img` and no placeholder element; a **cancelled** slot renders none even when `ImageUrl` is set; the week row and the month cell render none in either case.
- Mobile width collapses week/month to agenda (CSS-driven; assert the agenda list renders and the switcher is hidden).
- A bookable slot card's affordance deep-links to `/s/{slug}/book/{slotId}`; a cancelled card has none.
- Not-found + empty-with-action + loading-skeleton states.
- Booking gate closed (#3745): no card in any capacity state renders a book affordance; the honest «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.» line renders; the gate-open control case (a tenant with no gate) renders book affordances exactly as before.
- Filters (#5454): each dimension in isolation narrows the rendered set in agenda, week and month; two filters combined narrow by AND, not OR; a choice that hides every class of the period says so and offers the reset, and a period with no classes keeps its own words; the choice survives a period without it; each value carries its count given the other chips; clearing a filter («Усі») restores the full period's slots; a dimension with only one distinct value in the loaded window renders no trigger; a card's book link carries no filter-related query string in any filtered state; the JSON-LD `ServiceList` is identical with and without an active filter; changing period preserves the active filter selection.
- Calendar subscription (#5456): a studio with an active feed renders one subscribe link in the quiet row under the schedule (D52-K35), pointing at the exact URL the read returns (an opaque `.ics` URL, never a bare token or a practitioner-scoped one); a studio with no active feed (`GetStudioFeedSubscribeUrlAsync` → `null`) renders no link and no "enable" prompt; the link's presence is independent of the GBP link and Directions (each renders or omits on its own condition).

## Slice plan (#2846 → S1–S3, proposed)

- **S1 (this spec + read contract):** canon spec-first (this doc + a mockup), and the `GetPublicCalendarAsync` / `PublicClassSlot` read contract designed here — the review artifact and the thing the views depend on.
- **S2 — agenda view:** the default + mobile view over the new read, with the full four capacity states, the loading skeleton, and the empty-with-action state. The smallest shippable, self-contained increment (it's the current page done right).
- **S3 — week + month grids:** the desktop week/month views + the view switcher + tap-day→agenda drill; the `FlowCalendar`-reuse-vs-bespoke decision lands here.

## Discrepancies / backlog

- #3745 — the tenant-level booking-acceptance gate: schedule stays visible, book affordances drop, honest date line, above.
- #3763 — the honest line now also names the space's own opening date, not only booking's.
- The blueprint's "Implemented today → Public read endpoints" table is stale (the calendar/slots HTTP endpoints don't exist); reconciling that doc is epic #2845 AC 1 (sibling task), noted here so the read contract above is understood as **to be built**, not merely wired.
- Waitlist join UX (the "Full" state's affordance) is owned by the booking flow doc (`booking-flow-waitlist-availability.md`); this page only routes into it.
- ~~**The mockup's card is not the shipped card's shape**~~ **RESOLVED (#5445)** — the debt this line recorded ("reconcile it in the next change that touches this card's layout") was discharged by the change that added the cover thumbnail, which is exactly such a change. `mockup.html`'s `.cls-card` now draws the shipped anatomy: the optional leading thumbnail, then a text column of time · title · teacher, then the horizontal footer line carrying price · capacity · book affordance. The pre-#3391 two-column shape, and the teacher line (#3635) the mockup never gained at all, are both gone.
- ~~**`--sumi-3` fails AA on this surface, and three of this card's own meta lines still use it.**~~ **RESOLVED (#3438)** — `.cls-spots`/`.cls-spots--full` (12px), `.cls-card-time` (11px), `.cls-day-label` (11px), and the same pattern on the week/month grid (`.cls-week-dow`, `.cls-week-time`, `.cls-month-dow-cell`) moved to `--sumi-2`, matching `.cls-price--free`'s existing #3391 fix. The scan itself was also fixed: `AccessibilityTests`/`BrowserProfiles.ApplyPublicSurfaceThemeAsync` now sets the `flowos-theme` cookie + localStorage before navigating, so a `Theme.Dark` public-page case actually reaches `.lp-root`'s real dark state instead of silently re-photographing light (the mechanism gap the `#3393` regression escaped through).
- ~~**The studio avatar initial and book-button label sit under AA on `--take` in light theme (3.70:1); the empty-state link and today-markers sit under AA on `--paper` (3.60:1).**~~ **RESOLVED (#3493)** — measured while fixing #3438. Two distinct token swaps, both reusing existing tokens rather than new colours: (1) `--ink-on-take`-on-fill contexts (`.cls-studio-avatar`, `.cls-book-btn`, `.cls-month-num--today`) moved their background from `--take` to `--take-dark` (== `--take-hi`, 4.71:1 with `--ink-on-take`), the same pattern `Home.razor.css`'s `.lp-btn-primary` already used; (2) `--take`-as-text contexts (`.cls-empty-action`, `.cls-week-daynum--today .cls-week-dom`, `.cls-month-density`) moved to `--take-ink`, the text-safe darkened variant already defined in `radzen-theme.css` for exactly this case (5.11:1 on light `--paper`). Neither theme's button fill changed — dark theme's `--take` already cleared AA (6.49:1).
- ~~**The JSON-LD `ServiceList` omits the price it now has.**~~ **RESOLVED (#3963)** — each `Service` now carries an `offers` node built from the same `PublicClassSlot.PriceKopecks` the card renders (`JsonLdSchemas.ServiceList`), so the two cannot disagree. Three decisions worth keeping, because each had a plausible alternative that would have shipped a false statement: a **free** class (`null` or `0`, one state per *Price* above) is a zero-priced `Offer`, matching «Безкоштовно» rather than omitting the field, which would read as *price unknown*; one title run at **two prices** — a weekday and a weekend rate — becomes an `AggregateOffer` with `lowPrice`/`highPrice`, because picking either one is a false claim about the other; and the price is written **invariant** (`888.00`), since a comma separator under a `uk-UA` request is unparseable to a crawler and nothing on the page would look wrong.
- **`IPublicScheduleClient.GetPublicClassesAsync` has no production caller.** This spec calls it "the `/slots` list fallback for a non-calendar consumer"; grep finds only its declaration and its implementation. It is the only other public slot read, so anyone asking "does another public list still hide the price?" gets a misleading yes. Either delete it or keep this line current.
- **#5594 — card-structure complaint scoped to this page and `s/[Slug]/spec.md` only, not `/practitioners`.** The owner's 2026-09-13 walkthrough named all three public catalog surfaces, but `practitioners/spec.md`'s own Discrepancies entry (owner ruling 2026-09-01, #4903) already rules the trial mark out there — a practitioner row has no single `TenantId` — and its row carries no price/time/teacher/place fields to reorder in the first place (`PractitionerSearchResultReadModel` is name + avatar + disciplines). Removing the per-card trial pill here is what resolves the "marks compete on the footer line" half of that complaint for the two surfaces that actually have one.
