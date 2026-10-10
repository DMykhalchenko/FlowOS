# Booking widget (`/embed/s/{Slug}`) — page spec

| field | value |
|---|---|
| **Route** | `/embed/s/{Slug}` — query: `lang=uk\|en`, `theme=light\|dark`, `host=<origin>`, `utm_*` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Embed/BookingWidgetPage.razor` *(not built — #7250)* |
| **Layout** | `EmbedLayout` *(new, #7250)* — no header, no footer, no nav, transparent `<body>`; **not** `LandingLayout` |
| **Auth** | anon (`[AllowAnonymous]`) — and always anonymous in practice: the frame has no cookies (ADR-0024) |
| **Archetype** | Tenant-Mobile (conversion surface), drawn as an overlay |
| **Mockup** | [`mockup.html`](mockup.html) — a stand-in studio site, the trigger, and every sheet state |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | spec-done (#7248); implementation #7250 (page), #7251 (loader) |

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
   No account creation, sign-in, membership cover or trial offer in the frame — those are the full
   booking page's, reached by hand-off. No service catalogue, no generated time intervals. No
   month calendar: fourteen days fit one strip.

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
- **Colour.** Fill = the colour the studio chose in Settings → Integrations
  ([`BookingWidgetSettings`](../../../../components/BookingWidgetSettings/spec.md)); label ink = the one
  of `#ebe2cf` / `#181712` that holds **4.5:1** on that fill. The contrast claim is label-on-fill only:
  the button sits on a background FlowOS does not know, so its edge is not a contrast claim (the rule
  §3a already states for a plate).
- **Geometry.** `min-height: 48px`, padding `12px 20px`, radius `8px`, width by label, never full-width.
  `font: inherit` at weight 500 — it takes the site's typeface so it belongs to the page.
- **States.** hover (inside `@media (hover:hover)`): fill 8% darker; press: 1px sink; focus-visible: a
  2px outline in the label ink with a fill-coloured halo, so it is visible on any background.
  No disabled state: if the script cannot load, the element renders nothing and the page is unchanged.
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

Planes are tone steps (`--paper` sheet on a translucent scrim, `--paper-1` for hover/dock) — no shadow,
no border around the sheet (§0.2). The dock's confirm key is §3's take-coloured text key.

Closing removes the frame; reopening starts from the first step. Nothing is remembered between opens.

## Steps

`Loading → [1 Напрям] → [2 Викладач] → 3 Заняття → 4 Запис → Записано`, with *Hand-off*, *Занять немає*
and *Недоступно* as terminal branches.

**1 · Напрям / Discipline.** Rows: «Усі заняття», then each discipline that has at least one open class
in the window, with its count («9 занять на два тижні»). **Skipped when there is one discipline or
none.**

**2 · Викладач / Teacher.** Rows: «Будь-який викладач», then each teacher with an open class in the
chosen discipline — face (`FlowAvatar` rule: the person's photo, else the initial; never a placeholder
image), name, count. No link to a profile from here: a row is a choice, not navigation. **Skipped when
there is one teacher or none.** A class with no instructor is reachable only through «Будь-який».

**3 · Заняття / Classes.**
- **Day strip** — fourteen days from today as §0a choice chips (weekday above, date below), horizontal
  scroll, 48×56px each. The selected day is the tonal chip (`--take-lo` plane, `--take-ink` text). A day
  with no open class matching the filters is drawn muted and is not selectable. On open the first day
  that has a class is selected, not blindly today.
- **Classes of the day**, ascending, under «Ранок» (before 12:00) · «День» (12:00–17:00) · «Вечір»
  (from 17:00) — an eyebrow, purely visual; an empty part of the day draws no eyebrow.
- **Row** (§6d row law — the start time is the accent): start time · title · price at the right;
  beneath: teacher · duration («1 год (60 хв)», the `Detail.*` wording) · fill as six dots + «N з M»
  (booked of capacity — page-canon §6d's polarity for this family). Price reads «350 ₴» or
  «Безкоштовно»; a class with no price draws none. An online class adds «Онлайн» to the sub-line
  (#7178); the meeting link never appears.
- **Only classes with a free seat are listed.** A full class is absent, not greyed. An individual
  session by invitation is never listed (#6767).
- Times are the studio's local time, as on every public page. Showing the visitor's own zone is not in
  v1 (open point below).

**4 · Запис / Booking.** The chosen class restated — title, teacher, and the `FlowEventFacts` rows
«Початок» · «Тривалість» · «Ціна» — then the form, one field at a time, the same phases as the booking
page's guest form (#6230) with the account parts removed:

| Phase | Field | Dock key | Leads to |
|---|---|---|---|
| Phone | «Телефон» (`type=tel`) | «Далі» | standing lookup, before any code is sent |
| Name — `NoAccount` only | «Ім'я» (one word is a complete name, #6901) | «Надіслати код» | code |
| Code | «Код» (`inputmode=numeric`, `autocomplete=one-time-code`) | «Записатись» | booking |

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
«Оплата в студії — 350 ₴.» The dock offers «Записатись ще», which returns to step 3. Closing is the
scrim or the swipe.

## Hand-off — what the frame does not do

A hand-off is a plain link, `target="_blank" rel="noopener"`, to `/s/{Slug}/book/{SlotId}`. It is
rendered as a real `<a>` so the browser treats it as the visitor's own navigation — never a scripted
`window.open`. The frame stays open behind it on the same class.

| When | What the sheet shows instead of a confirm |
|---|---|
| The studio's policy is `OnlineRequired` and the class is priced | the class + «Це заняття оплачується онлайн. Запис завершується на сторінці студії — вона відкриється в новій вкладці.» + dock key «Продовжити на сторінці студії ↗». **No phone field, no in-frame booking** — a studio that requires prepayment keeps requiring it |
| The visitor chooses online payment under `Optional` | the link under the phone field |
| The phone already has a FlowOS account (`SignIn`, `HeldElsewhere`, `SplitAcrossAccounts`) | «Цей номер уже має акаунт FlowOS. Завершіть запис на сторінці студії — там ви ввійдете, і заняття з'явиться у вашому календарі.» + the same dock key + «Ввести інший номер». No code is sent |

The third row is the booking page's own reasoning (#6230): booking an account-holder as an unlinked
stranger in their own studio's CRM is wrong, and signing them in needs a cookie the frame cannot hold.
Whether a proven phone may book *as* its account without a sign-in is an open point below.

## Refusals

Mapped from the domain's message keys — the same keys `BookingPage.ErrorMessageFor` maps, so a key
added to one is added to both. Where the visitor lands matters as much as the text.

| Key | Text (uk / en) | Lands on |
|---|---|---|
| `booking.class_is_full` | «На це заняття вже немає місць. Оберіть інше.» / "This class is now full. Pick another." | **step 3**, list re-read |
| `booking.slot_not_open_for_booking`, `booking.class_already_started` | «Запис на це заняття вже закрито. Оберіть інше.» / "Booking for this class has closed. Pick another." | step 3, list re-read |
| `booking.duplicate_active_booking` | «Ви вже записані на це заняття.» / "You are already booked for this class." | stays; dock «Записатись ще» |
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
- AA in both themes for all text. The sheet uses FlowOS tokens only; the studio's colour is not used
  for text anywhere (see open point 1).
- Theme: `theme` query parameter, else `prefers-color-scheme`. Language: `lang` parameter.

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
| `Widget.Unavailable.Title` · `.Body` · `.Retry` | Сервіс тимчасово недоступний · Запис зараз не працює. Спробуйте за кілька хвилин. · Спробувати ще раз | Service temporarily unavailable · Booking isn't working right now. Try again in a few minutes. · Try again |

Existing strings are reused where the booking page already has them (`Booking.Guest.*`, `Detail.*`).
Counts use the app's plural forms («1 заняття», «2 заняття», «5 занять»).

## Data and privacy

- Reads only through `IPublicScheduleClient` — what `/s/{Slug}/classes` already shows. No instructor,
  client or tenant id is rendered or sent to the host.
- Seats are read when the list renders and re-read after any refusal; never cached, never stored.
- Messages to the host page carry a closed vocabulary (`widget_open`, `service_selected`,
  `booking_complete`, `close`) with a discipline name and a class start at most — no phone, no name.

## Open points (owner)

1. **Studio colour inside the sheet.** The chosen colour is on the trigger only; the sheet stays in
   FlowOS tokens, with §3's take-coloured confirm key. Extending the colour into the sheet (a filled
   confirm key) needs a ruling — §3a's table leaves `/s/*` and booking forms *not covered* until a page
   spec rules it, and that is not a call this spec makes.
2. **A returning account-holder.** v1 hands them off. Booking in the frame *as* their account on a
   proven phone, without a sign-in, would keep regulars on the studio's site but is a new command path.
3. **Step order** — fixed discipline → teacher in v1; a studio-chosen «teacher first» is undecided.
4. **Visitor's time zone, UTM capture** — tracked on #7251, not built in v1 unless ruled.

## Discrepancies / backlog

- Nothing is implemented: #7250 (page, headers, layout), #7251 (loader, trigger), #7249 (settings).
