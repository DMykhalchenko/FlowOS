# Book a venue-less event (`/events/{SlotId}/book`) — page spec

> **D33 (DEC-298, owner 2026-10-13):** the D28 guest form — name, phone, code, «Новини <імʼя викладача>» (on by default since DEC-457, see below), the consent line; no account switch and no price while the event has no payment.

> **«Новини {викладач}» — on by default (DEC-457, #14021; board `EventBook`):** the same rule as on the booking page of a space (`NewsSwitchDefault`, `FollowTeacher` = `left` / `true` / empty, `guestNews` on the way back). The follow edge records whether it was left on (`FollowEdge.LeftOn`). A person who unfollowed the teacher is not followed again by a switch left on (`FollowRefusal`, DEC-457 item 4); turning it on themselves follows.

> **#7319 layer 3c-1 — the sheet (board `EventBook`, D52-S12, D19-R2).** The booking state of this page is the sheet of a studio class, not a card: title, the teacher under it, the time as a range with the weekday, the place with its route («Маршрут»; «Онлайн» for an online class), and one solid action. A signed-in visitor books with no fields («Записатися»; a full class says «Заповнено» and offers no key); a guest meets **«Вже є акаунт? Увійти ›»**, which opens the sheet of ways to sign in and returns to this address. The scrim and the «×» lead back to the teacher's page when she has one, else `/discover`; from 1024 the sheet is the glass panel of the Desk boards (D52-L2, as on `/s/{Slug}/book/{SlotId}`). The not-found, already-started and confirmation states keep the page card. The people pair, the fill dots and the price row of the card are not on the board and are gone from this state; **the price is not shown (the board draws no payment — see «Deliberately not decided: money»)**. **#7319 layer 3c-2 — the guest's own path.** A guest's sheet carries «Ім'я» and «Телефон» side by side, the sign-in line, the switch **«Новини викладача» (off by default)** and the consent line («Підтвердимо телефон кодом — так з'явиться обліковий запис FlowOS … {Викладач} бачить ваші ім'я й телефон»), and one action «Записатися». The action asks the phone's standing and sends the code (the same orchestration, per-address budget and refusals as the booking sheet of a studio class — shared classes, not copies); the sheet then asks for the code and posts it, with the name, the phone and the switch, to **`POST /public/events/book/register`** (`PublicVenuelessGuestRegisterEndpoints`), a scriptless form door like `/public/book/register`: it verifies the code, resolves or creates the phone-keyed account (a name is required only to create one), signs the visitor in, **books the seat for the actor** through `ActorSlotBooker` — a class with no studio has no tenant, no CRM client, no membership, no trial and no payment step — follows the teacher through `IFollowClient` **only when the switch was on** (consent by an explicit action, D28; never one's own self), drains the outbox and redirects back to this address with `?booked={id}`; a refusal redirects with `guestPhone`, `guestName`, `guestError` and `guestFollow`, and the sheet restores them. The page shows the confirmation for a signed-in visitor on `?booked=`; it does not re-read the booking (a booking of a class with no studio has no read model on this page).
>
> **#11351 — the link card.** The page links the same card as `/s/{Slug}/book/{SlotId}` (#7545, D52-X20): `og:image` and `twitter:image` carry `/og/event/{slotId}-{hash}.png`, drawn on its first request from the public fields — the date and time, the teacher by name when their public profile is linkable, the price, the cover when the class has one (`SocialCardBuilders.VenuelessEvent`, read by `EventSocialCardSource` by the bare slot id). A confidential class, a class not open for booking and a tenant-owned one have no card; the page then shares as a bare line.

Trace ID: TRC-004, TRC-005

> **«Приватність і реклама» (DEC-456 item 7, #13976; `docs/architecture/meta-conversions.md` §3):** only a visitor who came by a Meta ad of the owner of this class sees the link, at the end of the consent line (board `EventBookAdConsent`). It opens a window over the form with one switch, on by default; what is typed in the form stays (`AdPrivacyBook`, from 1024 px the panel of `DeskAdPrivacy`). The form itself has no question and no switch. A posted guest form carries the click in the hidden field `AdClick`; country, cookie refusal and the switch are read from the request.

| field | value |
|---|---|
| **Route** | `/events/{SlotId:guid}/book` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/VenuelessBookingPage.razor` |
| **Layout** | `LandingLayout` (matches `BookingPage.razor`'s own choice — public, not the authenticated shell) |
| **Auth** | `[AllowAnonymous]` at the page, matching `BookingPage.razor`'s own reason: an unauthenticated visitor must still see the event summary and be offered a sign-in link with `returnUrl` back to this page, rather than the router redirecting them away before the page ever renders. The BOOKING action itself needs any signed-in FlowOS identity (matching `VenuelessBookingEndpoints.cs`'s own `.RequireAuthorization()` with no policy, including the lightweight phone-only accounts DEC-119/DEC-120 already allow through this door) — enforced by the page's own `SignInRequired` state, checked in code, not by the route attribute |
| **Archetype** | a strict subset of the Public class-booking page (`docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md`) |
| **Board** | `canvas/EventBook.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | new (#6523 Part 3); card follows EventDetail (#6754) |

## Purpose

`POST /venueless-events/{slotId}/book` (#5159/#5126/DEC-119) has worked end-to-end since it shipped,
but nothing in `src/Web` ever called it — no page, button, or link anywhere reaches it, and nothing
shows the event's owning practitioner a link to hand to a client either (Part 2's own manage page and
the create page's success step close that second half). This page is the missing entry point: a
client who has been handed the link books the event, or discovers they need to sign in first.

## Why a new, slug-less page — not `/s/{Slug}/book/{SlotId}`

`BookingPage.razor` is keyed on `{Slug}` throughout: the slot lookup, the studio's suspension check
(`ITenantStatusQuery.GetStatusAsync(Slot.TenantId)` — a non-nullable `TenantId`), the studio address
lookup, the payment-rail resolution, and the anonymous-guest CRM `Client` resolution all assume a
tenant that a venue-less slot does not have. `VenuelessBookingEndpoints.cs`'s own route
(`/venueless-events/{slotId}/book`, no slug) already states the same reasoning for the API side; this
page's route mirrors it for the same reason — there is no slug segment to key on.

## Component inventory

A single centred card (no `FlowMasterDetail`, no dock — this is a standalone public page, not a
detail drilled into from a feed), told in `EventDetail`'s language (*Event card follows EventDetail*
below): **title → people pair → «Початок» / «Тривалість» / «Записані» / «Адреса» / «Ціна» (one group of label/value rows, #6825/#6888)** + one primary
confirm button. The fields are the ones `EventDetail`'s own body already renders, via
`IEventDetailClient.GetAsync`'s venue-less-safe read (#6523 Part 1). No pay-timing step (see
*Deliberately not decided* below).

## Event card follows EventDetail (#6754, split out of #6746)

This door's card was the last surface still telling a class in the old flat language — a bare teacher
line, a start–end range, a plain fill bar with «Вільних місць». The `/s/{Slug}/book/{SlotId}` card moved to
`EventDetail`'s grammar in #6746 (`docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md` → *Event card follows
EventDetail*); this card follows it rather than restating it, so the two cannot drift. Since #6825 the fact group is the
shared **`FlowEventFacts`** (`docs/ui/components/FlowEventFacts/spec.md`) — one markup and one stylesheet for the studio
card, this card and `EventDetail`. What differs from the studio card, and nothing else:

- **People pair: teacher row, then a HOST row.** The teacher row is `[44px face] name / «Викладач»`; the face is
  `EventDetailViewModel.TeacherAvatarRef` (`/media/{ref}`), else the initial in `FlowAvatar`'s disc — a complete
  rendering, never a placeholder image. **No teacher → no teacher row**, and the title stays the one heading. A
  venue-less slot has no studio, so the studio row's MIRROR slot (face on the right, text right-aligned) carries
  the HOST row instead — the `role-host` icon on a paper tile in the face slot and the one line
  `Detail.HostToo`, exactly `EventDetail`'s own host row (owner ruling 2026-09-29). Always rendered.
- **Time is a start and a duration — never a range.** «Початок» — the calendar date as a muted companion
  (`2 жовт.`, no weekday) and the TIME as the value — and «Тривалість» («1 год (60 хв)», «1,5 год (90 хв)», under an
  hour just «45 хв»). Same `Detail.*` strings as `EventDetail`. The Success line keeps its own date-and-time
  restatement: there it names a booking, not a schedule.
- **Fill: booked of capacity, one indicator.** Six dots plus the exact ratio («1 з 12»), «Заповнено» in place of
  the dots once full, the label «Записані» at the left of one line with the indicator (#6825) — `EventDetail`'s and the feed card's reading, dots by ceil
  (one booking lights the first dot; the sixth stays dark until full). The old bar and «Вільних місць» text are
  retired, and with them the separate «Заповнено» panel under the card: the tag in the fill is the one statement
  that the class is full.
- **«Адреса» is a fact row under «Записані» (#6888, owner 2026-10-02).** Label «Адреса» at the left, the value right-aligned
  as a **link with the `location-pin` icon** (the maps deep link for the typed address, `StudioDirections.BuildAddressUrl`;
  `Location`, else the hall name when that is all there is). It replaces the standalone pin-and-text line that sat below the
  group, so the place reads like every other fact. No address → no row. A long address wraps in the value column.
- **«Ціна» is the last row, on its own line (#6888)** — 20px/600; a free class says «Безкоштовно». It no longer shares the
  «Записані» row («0 з 10  111 ₴» read as one value). Order: Початок, Тривалість, Записані, Адреса, Ціна.

## Behaviour

- On param-set: calls `IEventDetailClient.GetAsync(SlotId)`. `null` → `NotFound`. A model with
  `TenantId is not null` → `NotFound` as well (this door is for a venue-less slot only, matching
  `VenuelessBookingEndpoints.cs`'s own `booking.not_a_venueless_slot` refusal — a tenant-scoped link
  landing here is a wrong link, not a different case to render).
- `model.Status` is `Cancelled` → `Cancelled` (#14158, boards `EventBookCancelled`, `DeskEventBookCancelled`): the same
  sheet says «Скасовано» over the title and «Це заняття не відбудеться.» under the time, with one key «Інші заняття» to
  where the × leads (the teacher's page, else `/practitioners`). No fields, place or price; the same for a guest and a
  signed-in person. The reason the teacher gave is not shown. Any other status but `BookingOpen` → `NotFound`.
- `model.StartUtc <= now` → `AlreadyStarted`: the moment the booking door stops taking bookings (`IsBookableAt`, #14158).
- Not authenticated → `SignInRequired`: a link to sign-in carrying `returnUrl` back to this page (same
  shape `BookingPage.razor`'s own `SignInRequired` state uses), so confirming after sign-in lands the
  visitor back here rather than on a generic post-login destination.
- Confirm calls `IVenuelessBookingClient.BookAsync(SlotId, actorId)`. Success → `Success` (a plain
  confirmation, «Ви записані»/«ось деталі» — no receipt, no checkout, matching the endpoint's own
  response shape, which carries no payment reference at all). A domain refusal
  (`booking.duplicate_active_booking`, `schedule.slot_not_bookable`, an instructor-cannot-book-own-class
  refusal, or any other `InvalidOperationException`) renders inline via `DomainErrorLocalizer`, the
  same pattern every other booking surface in this module uses — never a crashed circuit (the same
  `try`/`catch` discipline `EventDetail.razor`'s own pay-step refusal law states: *the outcome is
  surfaced, never silently, and never left to propagate*).

## The sheet for a keyboard and a screen reader (D52-S3, #8968)

Nothing stands under this sheet, so its title stays `<h1>`. **Esc** closes it to where the scrim leads, and **Tab** stays inside the sheet (`wwwroot/js/public-booking-sheet.js`, shared with the `/s` and `/p` sheets). The page beneath is not `inert` here: there is none in the document. Closing is a navigation to another page, so the focus is not returned to the key that opened the sheet.

## Deliberately not decided: money

`BookingPaymentFlow.cs`'s own comment already states this door is outside the five-door
payment-timing-policy register: *"the timing policy is the VENUE's and a venue-less slot has none...
whether a priced venue-less class should charge its owner's rail anyway is a product question this
register does not answer."* This page does not answer it either. A priced venue-less slot booked
through this page collects no money — presence constitutes the booking act, the same standing rule
`EventDetail/spec.md`'s *Booking ≠ payment* states, but with no "оплатити зараз/пізніше" step behind
it, because no payment-timing policy exists for a venue-less slot to ask. **This is flagged as an open
question for the PR, not a silent design decision** — closing it needs a product ruling on whether/how
a venue-less event's owner collects money at all, which is out of #6523's own scope (an entry point to
the existing endpoint, not new booking or payment logic, per the issue's own text).

## After a first booking (#13771)

«Зберегти на наступний раз?» stands on the booked state of this surface too: see [the public booking page spec](../../../s/[Slug]/book/[SlotId]/spec.md).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading | skeleton matching the final card's layout (hero-less — a venue-less slot's own `HeroImageUrl` still renders when set, `EventDetail`'s own "omitted when none" rule for the rest) |
| not-found | «Такої події немає» — covers missing, a class that is not open for booking (a draft, a pause), and a tenant-scoped slot's link landing here |
| cancelled | «Скасовано», «Це заняття не відбудеться.» and the key «Інші заняття» (#14158) |
| already-started | «Подія вже почалася» — no confirm affordance, matching `EventDetail`'s own time-state banner wording for a begun class |
| sign-in required | a message + a sign-in link carrying `returnUrl` back to this page |
| confirming | the confirm button disables and swaps label, same convention every mutation surface in this module uses |
| success | «Ви записані» + the event's own summary restated (no separate receipt view — there is nothing to receipt, no payment happened) |
| refusal | `DomainErrorLocalizer`-localized message inline, confirm button re-enabled |

## Traceability

- Endpoint: `POST /venueless-events/{slotId}/book` is NOT called from this page — `VenuelessBookingEndpoints.cs`
  is the door for a caller with no Blazor circuit (a raw HTTP client, a future bot integration). This
  page, already inside a DI scope with an authenticated `ClaimsPrincipal`, resolves the same handlers
  directly (`CreateVenuelessBookingHandler`, `IsActorSlotInstructorHandler`, `IScheduleSlotRepository`)
  via the new `IVenuelessBookingClient` (`src/Web/FlowOS.Web/Booking/VenuelessBookingClient.cs`),
  replicating the endpoint's own guard order rather than sharing code with it — the same "every other
  `I*Client` resolves its handlers directly, never re-enters over HTTP" convention
  `EventDetailClient`/`ScheduleAdminClient` already follow.
- Read: `IEventDetailClient.GetAsync` — already venue-less-safe (#6523 Part 1), reused rather than a
  new query.
