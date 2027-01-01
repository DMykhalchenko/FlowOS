# Booking widget (`/embed/s/{Slug}`) — page spec

> **D43 (DEC-342, owner 2026-10-13):** the query takes `hall`, `teacher`, `discipline` (a filter on the read) and `variant`; the entry-point mark `utm_source=widget` + `utm_medium=flowos` (DEC-341); «розклад по днях» is «незабаром».

> **D30 (DEC-288, owner 2026-10-13):** the widget reads the space accent (`WidgetColour` overrides it), shows only free seats («Київ · лише вільні місця»), has the form of `/s` without the account switch and offers «Створити акаунт» after the booking; no path without a code.

> **«Новини простору» (DEC-457, #14021; board `WidgetBook`):** one switch above the consent line of the guest form, on the same default as the booking page (`NewsSwitchDefault`); a booking made with it on records the card's permission with the channel `Widget`, and a refused booking records nothing. A class of a teacher in a rented hall is handed to the booking page, so the widget never asks it.

| field | value |
|---|---|
| **Route** | `/embed/s/{Slug}` — query: `lang=uk\|en`, `theme=light\|dark`, `host=<origin>`, `tz=<IANA zone>`, `utm_*` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Embed/BookingWidgetPage.razor` · loader `wwwroot/embed/v1/booking-door.js` · frame script `wwwroot/js/embed-frame.js` · door config `Embed/BookingDoorEndpoints.cs` · read client `Embed/BookingWidgetClient.cs` · framing `Embed/EmbedFrameAncestors.cs` |
| **Layout** | `EmbedLayout` — no header, no footer, no nav, transparent `<body>`; **not** `LandingLayout` |
| **Auth** | anon (`[AllowAnonymous]`) — and always anonymous in practice: the frame has no cookies (ADR-0024) |
| **Archetype** | Tenant-Mobile (conversion surface), drawn as an overlay |
| **Board** | `canvas/Widget.html`, `canvas/WidgetBook.html`, `canvas/WidgetSettings.html`, `canvas/EmbedButton.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | **implemented, dark** behind `Release.Booking.EmbedWidget` (#7250 page, #7251 loader). Turning it on is #7258 |

**Decision record:** [ADR-0024](../../../../../adr/0024-embeddable-booking-widget-is-a-framed-flowos-page.md).
This spec does not restate it; where the two disagree, the ADR wins and this file is the defect.

## Purpose

A studio pastes two lines into its own website. Its visitor presses «Записатись» there, picks a class
and books it without leaving that site. The widget is the same public schedule and the same booking
path as `/s/{Slug}/classes` → `/s/{Slug}/book/{SlotId}`, in a sheet.

## Design rationale

1. **Who & where.** An anonymous visitor on a studio's site, on a phone first. They have not chosen
   FlowOS and may never have seen it; nothing may assume they know its controls.
2. **Primary action.** Book one class. Each step has exactly one way forward.
3. **Placement.** *Hierarchy:* title → the choice → the foot dock. *Mobile:* the confirm key sits on
   the foot dock, in thumb reach; back is top-left; nothing actionable in the top-right corner.
   *Proportion:* from 640px the dialog is 480px wide — a form never stretches. *Convention:* a choice
   row is the whole row, with a trailing chevron; no separate «Обрати» button per row.
4. **Interaction.** A choice row advances on tap (no confirm step for a choice — the dock appears only
   where there is something to submit). Back returns one step and keeps what was chosen. Submitting
   disables the key and relabels it. A refusal keeps the visitor on the step that can fix it.
5. **Not adding.** No inline always-visible schedule (owner, 2026-10-10). No «Працює на FlowOS» mark.
   No account creation and no sign-in in the frame — those are the full booking page's, reached by
   hand-off. No service catalogue, no generated time intervals. No
   month calendar: fourteen days fit one strip. No time-zone picker and no second clock for the
   sheet (*Which clock*).

## Two surfaces, two origins

| Surface | Lives in | Drawn by | Canon |
|---|---|---|---|
| **Trigger button** | the studio's page | the loader (`<booking-door>`, shadow root) | this spec → *Trigger* — it is outside FlowOS, so it follows the host, not the washi tokens |
| **Sheet** (everything else) | the frame, FlowOS origin | `BookingWidgetPage` | component-canon §0, §2, §4a, §4d, §6d, §9 |

The frame covers the viewport and is transparent; the scrim and the sheet are drawn inside it. The host
page's layout is not touched at any point, including on failure.

## Trigger

`<booking-door studio="{slug}">` renders one `<button>` and nothing else.

- **Label.** The element's own text if the studio wrote any (`<booking-door …>Записатися на йогу</booking-door>`),
  else `Записатись` / `Book a class` by language. Language: the `lang` attribute, else the host
  page's `<html lang>` when it is `uk` or `en`, else `uk`.
- **Colour.** Fill = the space's accent (D30-K2, #7516) — or the colour the studio chose in Settings → Integrations
  ([`BookingWidgetSettings`](../../../../components/BookingWidgetSettings/spec.md)) when it chose one (any colour other than that setting's default; the stored value has no «not chosen» state), which overrides it; an accent the widget's own two inks cannot carry at 4.5:1 is not used and the default stays. The loader's trigger and the frame's keys are the same resolved colour (`WidgetColours`); label ink = the one
  of `#ebe2cf` / `#181712` that holds **4.5:1** on that fill. The contrast claim is label-on-fill only:
  the button sits on a background FlowOS does not know, so its edge is not a contrast claim (the rule
  §3a already states for a plate).
- **Geometry.** `min-height: 48px`, padding `12px 20px`, radius `8px`, width by label, never full-width.
  `font: inherit` at weight 500 — it takes the site's typeface so it belongs to the page.
- **States.** press: 1px sink; focus-visible: a 2px outline in the label ink with a fill-coloured halo, so it is
  visible on any background. No hover state (the loader styles through the CSSOM, below) and no disabled state.
- **It renders only when there is a widget to open.** Before drawing anything the loader asks FlowOS for the
  studio's door (`/embed/v1/door.js?studio=…`): whether a widget exists, and its colour. No widget — the feature
  dark, an unknown studio, a studio off Pro, no site declared, or the script failing to load — and the element
  stays empty: the studio's page is exactly as it was. The answer is a **script**, not JSON, so no CORS is
  involved (ADR-0024 §4); it carries the colour and ink and nothing else.
- **It needs nothing relaxed on the studio's page.** Every style is set through the CSSOM, so a site whose own
  Content-Security-Policy forbids inline `<style>` and `style=""` still draws the button. The site does have to
  allow FlowOS's origin in `script-src` and `frame-src` if it sends a CSP at all.
- **Opening.** A click creates the frame (fixed, full-viewport, transparent, `color-scheme: light`), locks the
  page's scroll and moves focus into the frame. The frame URL carries `lang`, `theme` (the element's attribute,
  else the visitor's `prefers-color-scheme`), `host` (the page's origin), `tz` (the visitor's zone as the browser names it —
  `Intl.DateTimeFormat().resolvedOptions().timeZone`) and the page's own `utm_*` parameters.
- **Closing.** The frame asks to be closed (a tap on the scrim, a swipe down on the sheet, Escape inside it), or
  Escape is pressed on the page. The frame is removed — and with it the connection behind it — scroll is restored
  and focus returns to the trigger.
- **When the frame never arrives.** A frame the browser refused (a site the studio did not declare) or a server
  that is down fires no error a page can hear. If the frame has not said `ready` within 12 seconds the loader
  removes it and shows its own small panel — «Сервіс тимчасово недоступний» with «Закрити» — inside its shadow
  root, so the page's layout is still untouched.
- **Events for the studio's own analytics**, dispatched on the element and bubbling: `flowos:widget_open`,
  `flowos:service_selected`, `flowos:booking_complete` (each with `detail.discipline` and `detail.start` at most)
  and `flowos:close`. No phone, no name, no id.
- **Size.** 11.8 KB unminified, no dependency — under the 20–30 KB the owner's notes named; a test holds 20 KB as
  the ceiling.
- **Mockup:** state *0 · Сайт студії*.

## Sheet anatomy

| Part | Phone (< 640px) | From 640px |
|---|---|---|
| Container | bottom sheet, `max-height: 88dvh`, top corners `--r-xl`, grab handle | centred dialog, 480px, `max-height: min(720px, 86dvh)`, `--r-xl` |
| Closes by (§4d) | swipe-down, tap on the scrim, Escape | click on the scrim, Escape |
| Never | a ×, a header close key, a dock «Закрити» | same |
| Head | back (44px, top-left, hidden on the first step) · step title (serif) · studio name (muted, right) | same |
| Body | scrolls inside the sheet; `overscroll-behavior: contain` | same |
| Foot | §4a standalone foot-action dock, only on steps that submit; pads `env(safe-area-inset-bottom)` | same |

Planes are tone steps (`--paper` sheet on a translucent scrim, `--paper-1` for hover) — no shadow,
no border around the sheet (§0.2).

**The confirm key is filled with the studio's colour** (owner ruling 2026-10-10 — the page-spec ruling
component-canon §3a requires before a fill reaches a booking form; recorded in §3a's table). It is the
same key as the trigger: the studio's fill, the label ink that holds 4.5:1 on it, `min-height: 48px`,
padding `12px 20px`, radius `8px`, weight 500, width by label, centred in the foot. Hover is the fill 8%
darker, press a 1px sink, focus-visible a 2px outline in `--sumi` with 2px offset. **Pending/disabled**
is a `--paper-2` plane with a `--sumi-3` label — it stops looking like the action while it cannot be
taken. One filled key per step; any second key in the foot («Записатись ще») is a ghost text key. The
studio's colour appears nowhere else in the sheet: chips, links and marks stay in FlowOS tokens, so
the colour is never text and never the only carrier of a state.

Closing removes the frame; reopening starts from the first step. Nothing is remembered between opens.

## Steps

`Loading → [1 Напрям] → [2 Викладач] → 3 Заняття → 4 Запис → Записано`, with *Hand-off*, *Занять немає*
and *Недоступно* as terminal branches.

**The studio chooses which of the first two steps comes first** (owner ruling 2026-10-10): «Напрям»
then «Викладач» (the default — a studio sold by its classes), or «Викладач» then «Напрям» (a studio
sold by its people). It is one setting in
[`BookingWidgetSettings`](../../../../components/BookingWidgetSettings/spec.md) → *Перший крок*. The
second step always lists only what the first choice left: teachers of the chosen discipline, or
disciplines of the chosen teacher. The skip rule is unchanged and applies per step, in either order.

**1 · Напрям / Discipline.** Rows: «Усі заняття», then each discipline that has at least one open class
in the window, with its count («9 занять»). **Skipped when there is one discipline or
none.**

**2 · Викладач / Teacher.** Rows: «Будь-який викладач», then each teacher with an open class in the
chosen discipline — face (`FlowAvatar` rule: the person's photo, else the initial; never a placeholder
image), name, count. No link to a profile from here: a row is a choice, not navigation. **Skipped when
there is one teacher or none.** A class with no instructor is reachable only through «Будь-який».

**3 · Заняття / Classes.**
- **The line under the title** (D30-K3, #7516, board `Widget`): «{city of the studio's clock} · лише вільні місця» (`Widget.Header`; the city is the last segment of the zone id, named by `Widget.City.<segment>`), always shown, in the muted tone. There is no queue key in the frame — a full class is not in the list at all.
- **Day strip** — fourteen days from today as §0a choice chips (weekday above, date below; the first two read «Сьогодні» and «Завтра», D30-W1), horizontal
  scroll, at least 48×56px each (a named day grows to its label). The selected day is the tonal chip (`--take-lo` plane, `--take-ink` text). A day
  with no open class matching the filters is drawn muted and is not selectable. On open the first day
  that has a class is selected, not blindly today.
- **Classes of the day**, ascending, under «Ранок» (before 12:00) · «День» (12:00–17:00) · «Вечір»
  (from 17:00) — an eyebrow, purely visual; an empty part of the day draws no eyebrow.
- **Row** (§6d row law — the start time is the accent): start time · title · price at the right;
  beneath: teacher · duration («1 год (60 хв)», the `Detail.*` wording) · fill as six dots + «N з M»
  (booked of capacity — page-canon §6d's polarity for this family). Price reads «350 ₴» or
  «Безкоштовно»; a class with no price draws none. An online class adds «Онлайн» to the sub-line
  (#7178); the meeting link never appears. For a visitor in another zone it also carries the start on
  their own clock (*Which clock*).
- **Only classes with a free seat are listed.** A full class is absent, not greyed. An individual
  session by invitation is never listed (#6767).
- Times are the studio's local time, as on every public page — see *Which clock*.

## Which clock (#7257)

**The sheet runs on one clock, and it is the studio's.** The day strip, «Ранок · День · Вечір», every
row's start time and the «Початок» fact are the studio's wall time for every visitor, wherever they
are. A class in a hall happens on the studio's clock, so that is the one a visitor can act on; and a
sheet with two clocks would put the same class on two different days of one strip.

What changes is only what a visitor **in another zone** is told. "Another zone" is measured per class:
the visitor's zone (`tz`) has a different UTC offset from the studio's **at that class's start** —
never a comparison of zone names, since two names can share a clock and one name changes its offset
within the fourteen days. A visitor on the studio's clock, a frame opened with no `tz`, and a `tz` the
server does not know all see exactly the sheet described above, with nothing added.

| Where | A visitor in another zone sees |
|---|---|
| Step 3, under the day strip | one muted line naming the clock: «Час студії · GMT+3» / "Studio time · GMT+3" — the offset in force on the selected day |
| Step 3, an **online** class's sub-line | after «Онлайн»: «у вас 18:00» / "18:00 your time"; when that falls on another calendar day for them, the weekday leads — «у вас нд 23:30» / "Sun 23:30 your time" |
| Step 4 and *Записано*, the «Початок» fact | the studio's offset after the time — «10 жовт. 20:00 GMT+3» |
| Step 4 and *Записано*, an **online** class | one more fact row directly under «Початок»: «У вас» / "Your time" — their date and time, «10 жовт. 19:00» |

- **An in-person class never shows the visitor's time.** Naming the studio's clock is all it needs; a
  second time beside a hall class is the ambiguity this section exists to prevent.
- **An online class shows both**, studio first: the visitor joins from where they are, so their own
  clock is the one they can act on, and the studio's stays the row's accent so the list still sorts
  and groups by one clock.
- The offset is written `GMT+3`, `GMT-4`, `GMT+5:30`, `GMT` — no zone names, which would need a
  translated list of cities. It is text, not colour, and sits in the muted tone.
- The zone is the browser's statement, used only to format a time already public. It is validated
  against the server's zone list and never stored, logged or sent to the host page.
- Analytics events keep `detail.start` as the UTC instant; nothing about the visitor's zone is posted.

**4 · Запис / Booking.** The chosen class restated — title, teacher, and the `FlowEventFacts` rows
«Початок» · «Тривалість» · «Ціна» — then the form, one field at a time, the same phases as the booking
page's guest form (#6230) with the account parts removed:

| Phase | Field | Confirm key | Leads to |
|---|---|---|---|
| Phone | «Телефон» (`type=tel`) | «Далі» | standing lookup, before any code is sent |
| Name — `NoAccount` only | «Ім'я» (one word is a complete name, #6901) | «Надіслати код» | code |
| Code | «Код» (`inputmode=numeric`, `autocomplete=one-time-code`) | «Записатись» | booking |

**A phone that already has an account books as that account** (owner ruling 2026-10-10). When the
standing lookup answers `SignIn` — an account is keyed by this number — the name phase is skipped (the
account has a name), the code is sent at once, and a correct code books the class **for that account's
own CRM `Client`**: the linked client, the one the signed-in Confirm on the booking page resolves. The
code proves the phone; no session is created, no cookie is written, and the visitor is not signed in to
anything — the frame has booked on their behalf, once. Consequences the page must honour:

- The booking is made as the signed-in Confirm makes it: a usable membership is drawn on, a trial offer
  applies. *Записано* then says «Заняття покриває ваш абонемент.» or the trial wording in place of the
  pay-at-studio line — the same strings the booking page uses.
- The copy on the code phase is the neutral «Код надіслано на …», not the booking page's «код для
  входу»: nobody is being signed in.
- Nothing about the account is shown back — not its name, not its email, not its other bookings. The
  confirmed state shows the class and nothing else.
- It is a **new command path** (resolve the account by a proven phone → `ResolveOrCreateLinkedClient`
  → `CreateBooking`, with no authenticated actor), specified here and built in #7250 with its own
  tests; it is not the booking page's register door, which signs in.

- «Ввести інший номер» under the name and code fields returns to the phone phase (a quiet link-button,
  44px target).
- Each phase focuses its field on open with `preventScroll` (#6747), so the keypad rises under the
  class summary.
- There is **no email field and no «create an account» checkbox**: an account cannot be created in a
  frame, and the email's only use on the booking page is for that account.
- Under the phone field, when the class is priced and settles at the studio: «Оплата в студії.» When
  the studio's policy also offers online payment (`Optional`): a link «Оплатити онлайн на сторінці
  студії ↗» — the hand-off below.

**Записано / Confirmed.** A check mark, «Вас записано», the class as fact rows, and — when priced —
«Оплата в студії — 350 ₴.» Below it the link **«Створити акаунт»** (D30-K1, board `WidgetBookDone`): a real link that opens the one door of FlowOS (`/account/sign-in`, D32-A1: there is no separate registration) in a new
tab, with one line saying that the site of FlowOS opens and nothing changes here — the frame holds no cookie, so an account is made OUTSIDE it and AFTER the booking. The dock offers «Записатись ще»,
which returns to step 3. Closing is the scrim or the swipe.

**Consent line (D30-K1, board `WidgetBook`).** On every step that leads to the booking (name, code, confirm) a small line says that booking is the consent to the terms and the privacy policy of FlowOS
(both open outside the frame), that the space sees the name and phone, and that «Обліковий запис FlowOS можна створити після запису.» There is no account switch, no e-mail field and no checkbox on any step.

**Місце зайняли / Taken (D30-K4, board `WidgetBookTaken`).** When the last seat goes while the form is being filled (`booking.class_is_full` on the booking call) the visitor stays on the class: a plate «Останнє
місце щойно зайняли» with the saved name and phone, a line saying the queue opens on the booking page of the space, the filled key «Стати в чергу на сайті FlowOS» (a real link to `/s/{slug}/book/{slot}`) and the
quiet link «Інші заняття ›» back to step 3. The queue itself is a page of /s, not a state of the frame.

## Hand-off — what the frame does not do

A hand-off is a plain link, `target="_blank" rel="noopener"`, to `/s/{Slug}/book/{SlotId}`. It is
rendered as a real `<a>` so the browser treats it as the visitor's own navigation — never a scripted
`window.open`. The frame stays open behind it on the same class.

**The link says where the visitor came from (#7263).** Its query carries the `utm_*` the frame was
opened with and `fos_ref=<host>` — the studio's site, present only when it is on the declared list.
The full page cannot learn either on its own: it does not see the frame's URL, and FlowOS pages send
no referrer. See *Data and privacy*.

| When | What the sheet shows instead of a confirm |
|---|---|
| The studio's policy is `OnlineRequired` and the class is priced | the class + «Це заняття оплачується онлайн. Запис завершується на сторінці студії — вона відкриється в новій вкладці.» + dock key «Продовжити на сторінці студії ↗». **No phone field, no in-frame booking** — a studio that requires prepayment keeps requiring it |
| The visitor chooses online payment under `Optional` | the link under the phone field |
| The phone cannot be tied to one account (`HeldElsewhere`, `SplitAcrossAccounts`) | «Цей номер прив'язаний до акаунта FlowOS з іншим способом входу. Завершіть запис на сторінці студії.» + the same key + «Ввести інший номер». No code is sent |

The third row is the booking page's own refusal (#5403, #6230): a code cannot choose between two
accounts, so the frame does not guess — the full page's sign-in sorts it out. A phone keyed to exactly
one account is **not** handed off; it books in the frame (step 4).

## Refusals

Mapped from the domain's message keys — the same keys `BookingPage.ErrorMessageFor` maps, so a key
added to one is added to both. Where the visitor lands matters as much as the text.

| Key | Text (uk / en) | Lands on |
|---|---|---|
| `booking.class_is_full` | the plate of *Taken* (above); «На це заняття вже немає місць. Оберіть інше.» / "This class is now full. Pick another." remains the text when the class is found full while the list is re-read | the class, *Taken* |
| `booking.slot_not_open_for_booking`, `booking.class_already_started` | «Запис на це заняття вже закрито. Оберіть інше.» / "Booking for this class has closed. Pick another." | step 3, list re-read |
| `booking.duplicate_active_booking` | «Ви вже записані на це заняття.» / "You are already booked for this class." | stays; «Записатись ще» |
| `booking.instructor_cannot_book_own_class` | «Викладач не може записатися на власне заняття.» / "A teacher can't book their own class." | stays |
| `tenant.suspended`, `tenant.booking_not_open` | «Студія зараз не приймає записи.» / "This studio isn't taking bookings right now." | *Занять немає* |
| `auth.phone_otp_incorrect` · `_expired` · `_attempts_exceeded` · `_not_found` · `_already_used` | the booking page's `Booking.Guest.Error.Otp*` strings, reused | code phase |
| `auth.sms_provider_not_configured`, `auth.phone_otp_send_failed` | «Не вдалося надіслати код. Спробуйте ще раз.» / "We couldn't send the code. Try again." | phone phase |
| `guest_rate_limited`, HTTP 429 | «Забагато спроб. Спробуйте за кілька хвилин.» / "Too many attempts. Try again in a few minutes." | stays |
| anything else | *Недоступно*, and the key is logged (`RefusalIsUnexplained`, #5570) | — |

A refusal is an inline box above the content it concerns (`role="alert"`), a tonal plane with full-ink
text — not a colour-only signal.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | three row-height skeletons in the sheet, shown after 150ms; the sheet's size does not change when rows arrive |
| empty data | *Занять немає*: «Найближчими двома тижнями відкритих занять немає.» / "No open classes in the next two weeks." — no action; the visitor closes. A selected day that became empty: «У цей день вільних занять немає.» + a link to the nearest day that has one |
| partial failure | not applicable — one read feeds the sheet |
| validation failure | under the field, the form stays put: «Вкажіть номер телефону» · «Вкажіть ім'я» · «Введіть код» |
| unauthorized / forbidden | not applicable — the surface is anonymous |
| tenant missing / suspended / not entitled | the frame does not render at all (`frame-ancestors 'none'`, ADR-0024 §3); the loader shows *Недоступно* in its own minimal markup |
| mutation pending | the dock key is disabled and reads «Надсилаємо…» / «Записуємо…» |
| mutation success | *Записано* |
| mutation failure | *Refusals* above |
| circuit lost | *Недоступно*: «Сервіс тимчасово недоступний» + «Запис зараз не працює. Спробуйте за кілька хвилин.» + dock «Спробувати ще раз» (reloads the frame). The framework's own reconnect overlay is not shown in the frame |

## Motion and accessibility

- The sheet rises 24px over 220ms on open; `prefers-reduced-motion` → it appears in place. Nothing
  else moves: no step-slide, no skeleton shimmer under reduced motion.
- `role="dialog"`, `aria-modal="true"`, labelled by the step title. Focus moves into the sheet on open,
  is trapped while it is open, and returns to the trigger on close (the loader does the return).
  Each step change moves focus to the step title.
- Every target ≥ 44px; rows 56px; dock keys 48px. Body text ≥ 16px in inputs (no iOS zoom).
- Day chips are buttons with `aria-pressed`; an unselectable day is `disabled`, not merely pale. The
  fill is dots **and** «N з M» — never the dots alone.
- AA in both themes for all text. The studio's colour is a fill under a computed ink (the confirm
  key), never a text colour.
- Theme: the `theme` query parameter (`light` \| `dark`), else light. The framed document cannot usefully read
  `prefers-color-scheme` on its own behalf — the loader reads it on the host page and passes it (#7251).
  Language: the `lang` parameter.
- **The framed document declares `color-scheme: light` in both themes**, and the loader declares the same on the
  `<iframe>`. A frame whose colour scheme differs from its embedder's is given an opaque canvas by the browser,
  whatever its background says: measured live, the dark-themed widget blacked out the studio's page behind the
  scrim. The dark theme is the tokens, not the UA scheme.

## Strings (new — `PublicResource`, prefix `Widget.`)

| Key | uk | en |
|---|---|---|
| `Widget.Trigger` | Записатись | Book a class |
| `Widget.Title` | Запис | Booking |
| `Widget.Step.Discipline` · `.Teacher` · `.Classes` | Напрям · Викладач · Заняття | Discipline · Teacher · Classes |
| `Widget.AllClasses` · `Widget.AnyTeacher` | Усі заняття · Будь-який викладач | All classes · Any teacher |
| `Widget.Part.Morning` · `.Day` · `.Evening` | Ранок · День · Вечір | Morning · Afternoon · Evening |
| `Widget.Next` · `.SendCode` · `.Confirm` · `.BookAnother` | Далі · Надіслати код · Записатись · Записатись ще | Next · Send code · Book · Book another |
| `Widget.PayAtStudio` | Оплата в студії. | Pay at the studio. |
| `Widget.PayOnlineLink` | Оплатити онлайн на сторінці студії ↗ | Pay online on the studio's page ↗ |
| `Widget.Continue` | Продовжити на сторінці студії ↗ | Continue on the studio's page ↗ |
| `Widget.Confirmed` | Вас записано | You're booked |
| `Widget.CreateAccount` · `.CreateAccount.Hint` | Створити акаунт · З акаунтом FlowOS ваші записи будуть в одному місці. Відкриється сайт FlowOS — тут нічого не змінюється. | Create an account · With a FlowOS account your bookings are in one place. The FlowOS site opens — nothing changes here. |
| `Widget.Consent.AccountAfter` | Обліковий запис FlowOS можна створити після запису. | An FlowOS account can be created after you book. |
| `Widget.Taken.Title` · `.Body` · `.Hint` · `.Queue` · `.Others` | Останнє місце щойно зайняли · Поки ви заповнювали, хтось записався раніше… · Черга відкриється на сторінці запису простору… · Стати в чергу на сайті FlowOS · Інші заняття › | The last seat has just been taken · Someone booked before you finished… · The queue opens on the space's booking page… · Join the queue on the FlowOS site · Other classes › |
| `Widget.StudioClock` | Час студії · {0} | Studio time · {0} |
| `Widget.YourTime` · `Widget.YourTimeOn` | у вас {0} · у вас {0} {1} | {0} your time · {0} {1} your time |
| `Detail.FactYourTime` | У вас | Your time |
| `Widget.Unavailable.Title` · `.Body` · `.Retry` | Сервіс тимчасово недоступний · Запис зараз не працює. Спробуйте за кілька хвилин. · Спробувати ще раз | Service temporarily unavailable · Booking isn't working right now. Try again in a few minutes. · Try again |

Existing strings are reused where the booking page already has them (`Booking.Guest.*`, `Detail.*`).
Counts use the app's plural forms («1 заняття», «2 заняття», «5 занять»).

## Data and privacy

- Reads only through `IPublicScheduleClient` — what `/s/{Slug}/classes` already shows. No instructor,
  client or tenant id is rendered or sent to the host.
- Seats are read when the list renders and re-read after any refusal; never cached, never stored.
- **Where the booking came from (#7256).** A booking made in the frame keeps the campaign the visitor arrived
  with, in the same `AttributionInfo` every other booking uses: exactly `utm_source`, `utm_medium`,
  `utm_campaign`, `utm_term` and `utm_content` from the frame URL — no other parameter is read — and, as the
  referring host, the studio's site **only when it is on the studio's declared list**. Each value is trimmed,
  stripped of control characters and cut to 120 characters on the server. With none of them there is no
  attribution at all. It lives as long as the booking and is shown to the class's host and teacher in the
  sign-up list ([`EventDetail`](../../../../components/EventDetail/spec.md) → *The row*).
- **A booking that ends on the studio's page (#7263)** records the same source, by a different road: the
  hand-off link carries those values, and the booking page's own first-touch capture (`attribution.js`)
  stores them on landing — `fos_ref` as the referring host, unless the browser reported a real cross-site
  referrer. Two limits follow from that road. It is **first-touch**: a visitor whose browser already holds
  an earlier touch on FlowOS keeps that one, where the same booking made in the frame would have named the
  studio's site. And `fos_ref` is read from a URL, so on the full page it is a statement, not a checked
  fact — the same standing as every `utm_*` value beside it.
- Messages to the host page carry a closed vocabulary (`widget_open`, `service_selected`,
  `booking_complete`, `close`) with a discipline name and a class start at most — no phone, no name.

## Owner rulings (2026-10-10)

Three points this spec first raised as open were ruled on the same day, and are written into the
sections above:

1. **The studio's colour reaches into the sheet** as the filled confirm key (*Sheet anatomy*).
2. **A returning account-holder books in the frame, as their account**, on a proven phone and without
   a sign-in (*Steps → 4*).
3. **The studio chooses the order of the first two steps** (*Steps*).

## Open points

- **A visitor's own clock for the whole sheet.** *Which clock* keeps the studio's clock even when every
  listed class is online. A studio that teaches only online to another country may want the strip on
  the visitor's clock; that is a studio setting, not a guess the sheet makes, and nobody has asked.
- **A recognised member under `OnlineRequired`.** The hand-off is decided before the phone is known, so
  a member whose membership would cover the class is still sent to the full page. Correct, one tab more
  than ideal; revisit if studios that require prepayment report it.

## Discrepancies / backlog

The page is dark behind the release flag until the loader (#7251) lands. What differs from the sections above:

- **Closing and focus are the frame script's, not the circuit's.** `embed-frame.js` is a plain script, so a tap on
  the scrim, Escape and the swipe still close the sheet with the circuit down. It also keeps Tab inside the sheet;
  the page moves focus to the step title on each step change, and to the field on a form phase.
- **The trigger shows on a site the studio did not declare.** The door config cannot know who is asking, so the
  button appears wherever the snippet is pasted; on an undeclared site a click ends, after the 12-second wait, in
  the loader's «Сервіс тимчасово недоступний» panel. The fix for the studio is to declare the site.
- **The loader has no automated test of its behaviour.** There is no JavaScript test runner in this repo. A text
  guard holds its origin/source check, the absence of a wildcard target and its size; the behaviour is exercised
  by `probe-7251-loader.js` against a live cross-site frame.
- **A proven phone is remembered for fifteen minutes, in the circuit.** After a code is verified, the visitor
  can book another class — or pick a different one when the first filled up — without a second code: the sheet
  shows the number and one «Записатись» key. The proof lives in server memory (`WidgetPhoneProof`), is never a
  value a browser supplies, and the number's standing is asked again at every booking. «Ввести інший номер»
  discards it. This is not in *Steps* above because it has no screen of its own beyond that one key.
- **No email is asked.** A guest booked here has a name and a phone.
- **A member under `OnlineRequired` is handed off** even when their membership would cover the class: the
  hand-off is decided before the phone is known.
- **Online payment offered under `Optional` is a link, not a choice.** The frame books "pay at the studio"; the
  link under the phone field opens the full page for a visitor who would rather pay online.
- **The response still carries a `Set-Cookie`** for the framework's antiforgery token. A cross-site frame's browser
  drops it (`SameSite`), and the page never depends on it — the live probe read `document.cookie` as empty
  through a whole booking — but "the frame sets no cookie" is true of the browser, not of the HTTP response.
- **The framework's own framing headers are overridden for an allowed frame.** The Razor Components endpoint appends
  `Content-Security-Policy: frame-ancestors 'self'` and antiforgery adds `X-Frame-Options: SAMEORIGIN`, both after
  `SecurityHeadersMiddleware` has run; either alone refuses the frame. The middleware re-asserts its policy at
  `Response.OnStarting` for that response only.
- **Refusal copy.** `…slot_not_open_for_booking` and `…class_already_started` return to
  the class list, re-read, with the reason above it (`booking.class_is_full` after the send is the *Taken* screen, #7515); every other mapped refusal stays on the form. An unmapped
  key shows «Щось пішло не так. Спробуйте ще раз.» and is logged, rather than the *Недоступно* screen the table
  above names — the sheet is still usable, and blanking it would lose the class the visitor chose.
- **"The studio's clock" is one configured zone, not a per-studio one.** `StudioTime` is a single zone for the whole
  app (#3058, owner ruling 2026-07-19); `Tenant.TimeZoneId` exists and is not read at display sites. *Which clock*
  inherits that: a studio outside the configured zone would have the wrong clock named, here as on every public page.
- Follow-up: #7258 (turn the flag on, then remove it).
