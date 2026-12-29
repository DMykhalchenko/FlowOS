# EmailLetter — spec

> **D42 (DEC-337, owner 2026-10-13):** a table of details, one button, a footer with the reason and the requisites from one source, the sender name «{Простір} через FlowOS», «Це не я» in the new-sign-in letter after DEC-295.

| field | value |
|---|---|
| **Type** | `EmailLetter` |
| **Source** | [`src/Web/FlowOS.Web/Notifications/Letter/`](../../../../src/Web/FlowOS.Web/Notifications/Letter/) — `EmailLetterRenderer` (markup), `EmailLetterComposer` (policy), `EmailLetterMoodMap` (the 22 keys), `EmailLetterPalette` (the literal hex). Not a `.razor` surface — see *Production-markup rules* |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §14 — Transactional letter (foreign surface) |
| **Vocabulary** | *(foreign surface — not Feed / Form / Settings, and not a system surface either; it renders outside the app)* |
| **Board** | `canvas/MailReceipt.html`, `canvas/MailRequired.html`, `canvas/MailReceiptDark.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | [`../FlowWordmark/brand/wordmark-mono.svg`](../FlowWordmark/brand/wordmark-mono.svg) — the mark, from which the letter's PNG is rendered |
| **Blueprint** | [`../../blueprints/notifications-ux.md`](../../blueprints/notifications-ux.md) — the channel taxonomy this letter serves |
| **Architecture** | [`../../../architecture/notification-architecture.md`](../../../architecture/notification-architecture.md) — owns the pipeline, the resolver and the template catalogue |
| **Status** | implemented (#4124; ВІДМОВА `Reply-To` #4142; ВІКНО deadline row #4143) — **except** rendering in a real mail client, which no automated gate can do |
| **Unblocked** | #4124 (shell implemented, `EmailTemplateResolver` → `EmailLetterComposer` → `SmtpEmailSender`) |

## What it is

The single HTML shell every outbound FlowOS email renders inside. One shell, **six moods**, wrapping
the 22 `Email.*` templates the product sends today (§ *Mood → template key map*). It is the HTML half
of a `multipart/alternative` message — the existing plain-text body stays as the first alternative and
is never removed.

That transport landed in #4128 (`EmailMessage.HtmlBody`, `SmtpEmailSender` emitting the two parts in RFC
2046 order — plain first, HTML second). The shell itself landed in #4124.

**One property holds the whole design together: `HtmlBody` is OPTIONAL, and every path that cannot build a
letter answers `null` rather than throwing.** No configured base URL, a template key with no mood, a digest
carrying one — each sends exactly the plain-text message the product sent before any of this existed. The
HTML part is an addition to a message that already works, which is why wiring it in cannot lose mail.

It is **not** a Blazor component and does not live in `src/Web/**` as a rendered surface. It is a
string template composed server-side in the Notifications module, which is why it gets a spec here
but no `.razor` source line above.

## Why email is a surface kind of its own

§12 and §13 named a *system surface* — a notice that is neither Feed, Form nor Settings but still
renders inside the app, under our CSS, in our browser. A letter is one step further out: it renders
in **someone else's client**, under that client's CSS engine, with our stylesheet partly or wholly
rewritten. That is a different kind of foreignness and it changes which canon laws are even
expressible.

**The letter does not inherit the two load-bearing laws (§0) — it restates them in what email can
render.** Taking them one at a time, because the split is not intuitive:

| §0 law | Survives into email? | What the letter does |
|---|---|---|
| **Boundaries by tone, never a line** (law 2) | **Yes.** A solid `bgcolor` on a table cell is the single most portable thing in HTML email — it renders in Outlook's Word engine, which fails at almost everything else. | Kept as-is. The fact block is a `--paper-1` step above `--paper`; the letter is a `--paper` plane on a `--paper-deep` page. Zone separation is a tone step here exactly as it is in the app. |
| **Lines, not boxes** (law 1) | **Half.** A 1px hairline renders fine. The part that does not survive is *alive* — `scaleX` growth, the take-line lighting at focus, `:hover`, `backdrop-filter`, CSS custom properties in Outlook. | The letter keeps lines and drops aliveness. There is no state to express: a letter is read once and never interacted with beyond one click. **A static line is not a degraded alive line here — it is the correct line**, because nothing about a letter changes while you look at it. |
| **No fills** (§0 consequence, §3) | **No.** This is the one law email breaks, and § *The filled CTA* argues why. | Exactly one filled element per letter, and only when a destination exists. |

The letter therefore gets its own canon section rather than being ruled by §12's. Name the surface
kind rather than bend an existing one — the same move §12 made for the consent notice.

## Anatomy

Nine blocks, top to bottom. Four are conditional; the mood decides which (§ *The six moods*).

| # | Block | Always? | Content | Type |
|---|---|---|---|---|
| 1 | **Preheader** | always | First ~90 characters of the plain-text body, hidden from the rendered letter, shown by the inbox as the preview line | `display:none` |
| 2 | **Wordmark** | always | The `flow` mark, centred, PNG (§ *The wordmark is a PNG*) | 140 × 50 CSS px |
| 3 | **Mood rule** | always | A 1px full-bleed hairline directly under the wordmark, in the mood's accent ink | `--line` width, accent colour |
| 4 | **Eyebrow** | always | The mood's **short label** (one word, or two where one cannot carry the ask), uppercase, letter-spaced | 11px `--sans`, accent ink |
| 5 | **Headline** | always | The template's resolved `Subject`, verbatim — never a second copy written for the letter | 26px/1.25 `--display`, `--sumi` |
| 6 | **Prose** | always | The template's resolved `Body`, verbatim. `\n\n` → new paragraph, single `\n` → `<br>` | 16px/1.6 `--sans`, `--sumi-2` |
| 7 | **Fact block** | conditional | Label/value rows on a `--paper-1` tone step | § *The fact block* |
| 8 | **Call to action** | conditional | One filled cell, one destination | § *The filled CTA* |
| 9 | **Postscript** | conditional | One quiet line above the footer — the security note, or the "reply and a person will help" note | 13px, `--sumi-3` |
| 10 | **Footer** | always | Sender identity, why this letter arrived, and the opt-out **only where the category permits one** | 11px, `--sumi-3` |

The footer's opt-out is not unconditional: `notifications-ux.md` → *Taxonomy* makes transactional mail
non-opt-outable, so a password reset carries no unsubscribe link and must not fabricate one. Operational
mail links to the preference matrix in settings rather than to a one-click unsubscribe, because the
preference is per-category-per-channel and a single link cannot express which one the reader meant.

### The accent ink touches exactly two things

The mood rule (3) and the eyebrow (4). **Nothing else.** Not the headline, not the prose, not the fact
values, not the footer.

This is a deliberate rationing, and the reason is §0's contrast floor — *decoration may dissolve;
content always holds full contrast*. A mood expressed by tinting the body text would trade the
reader's ability to read the letter for the writer's ability to signal a category, and it would put
five or six hues into a surface the washi system deliberately keeps to one accent at a time. One word
and one line carry the mood; the letter itself stays ink on paper.

One exception, named because it is the only one: in the **Вікно** mood the deadline's *value* in the
fact block is set in the accent ink (§ *The six moods*), because the deadline is the entire reason
that letter was sent.

## The six moods

A mood is **not a colour**. It is a pair — *(accent ink, block set)* — and two moods may share an ink
while differing in structure. That is intended. There are more distinguishable letter *purposes* than
there are accent tones in the washi palette, and inventing a sixth hue to keep a 1:1 mapping would
break §2's discipline for the sake of a table's tidiness.

Moods are named by what the letter **asks of the reader**, not by which module sent it. The mood's *name*
(КЛЮЧ, ЗВЕРШЕНО, …) is this spec's identifier. The **eyebrow** the reader sees is plain words that say the
ask outright. They were first the mood names themselves, and «Звершено», «Рух», «Вікно» and «Черга» said
nothing to a reader who has not read this spec. The owner ratified the reader-facing set on 2026-09-19
(#5892). A label may be two words where one cannot carry the ask («Не пропустіть», «Потрібна дія»).

| Mood | Eyebrow shown (uk / en) | Accent ink | Fact block | CTA | Postscript | Keys |
|---|---|---|---|---|---|---|
| 1 | **ДОСТУП** / KEY | `--take-ink` | never | **always** | security note | 2 |
| 2 | **ГОТОВО** / SETTLED | `--take-ink` | when facts exist | never | — | 4 |
| 3 | **ЗМІНИ** / MOVEMENT | `--wave-ink` | **always** | when resolvable | — | 4 |
| 4 | **НЕ ПРОПУСТІТЬ** / WINDOW | `--ouchre-ink` | **always** (carries the deadline) | when resolvable | — | 3 |
| 5 | **ПОТРІБНА ДІЯ** / QUEUE | `--ouchre-ink` | never | when resolvable | — | 5 |
| 6 | **ВІДМОВА** / REFUSAL | `--rose-ink` | never | **never** | reply-to note | 2 |

**1 · КЛЮЧ** — *you asked for access; here it is.* The link **is** the message, so the letter is
stripped to it: headline, one line of prose, the button, and a security postscript ("if it wasn't you,
ignore this — nothing has changed"). No fact block, ever: there is nothing to tabulate and a table
next to a credential link is a phishing silhouette. `--take-ink` because the outcome is one the reader
initiated and wants.

**2 · ЗВЕРШЕНО** — *something you wanted has settled; nothing to do.* The only mood with **no CTA at
all** by rule rather than by plumbing. A letter that reports a finished thing and then offers a button
teaches the reader that every letter has a button, which is what makes the ones that matter invisible.

**3 · РУХ** — *something moved in work you host.* Host-facing, factual, unhurried. The fact block is
mandatory because these are the templates whose `.Body.Templated` variants already interpolate a name
and a class — the facts exist in the parameters and belong in rows, not in a sentence. `--wave-ink`:
informational, the brand's own flow tone, no urgency claimed.

Its CTA reads *"when resolvable"* like moods 4 and 5. Three of its four keys now resolve: since **#4139**
the three `booking.host_*` carry their destination **on the notification** — decided at dispatch, where
which recipient branch answered was still known — so a РУХ booking letter renders a button, and the two
recipients of one template key get **different** ones. Only `platform.conversion_lead_captured` still has
no route. This was the mood where the gap bit hardest, because these are the letters whose bodies end
*«Деталі — у FlowOS»*; that promise is now kept. Keep the block conditional regardless — the fourth key
has no destination, and a mood must never hard-require a button the plumbing cannot supply.

> **Corrected in #4124: `platform.conversion_lead_captured` gets NO fact block, and this spec was wrong to
> call it "the only five-row block".** The claim was made from the parameter list without reading the body
> the parameters go into. `Email.platform.conversion_lead_captured.Body.Templated` is not a sentence — it is
> **already the table**: *"A visitor left their contact on /bring-flowos:"* followed by `Name:`, `Email:`,
> `City:`, `Discipline:`, `Submitted:` on their own lines, in both cultures. Rendering the block as well
> prints those five pairs twice in one letter, which no reader would read as a design.
>
> The other three РУХ keys are unaffected and are what the mood was actually written for: their
> `.Body.Templated` reads *"Olena just booked a spot in Yoga."*, so the rows re-present in scannable form
> what the prose states in passing. **That is the test for a fact block — is there prose to re-present?** —
> and it is the rule to apply to the next key, rather than "does the key have parameters".
>
> Stripping the list out of the plain-text body instead was considered and rejected: that list is the whole
> of #3922 (an administrator told a lead exists and given no way to reach the person), and the plain part is
> what a text-only client, a screen reader and a spam filter all read.

**4 · ВІКНО** — *yours for a while; act or lose it.* The distinguishing block is a deadline row whose
**value** is set in `--ouchre-ink` — the one place an accent leaves the eyebrow. `telegram.waitlist.promoted`
is the archetype: a seat held for two hours.

As of #4143, `telegram.waitlist.promoted` carries the hold expiry as a notification parameter
(`{DeadlineAt}`, formatted in the recipient's culture) and renders the deadline row in `--ouchre-ink` —
`EmailLetterFact` has a `Deadline` kind alongside `Numeric` for exactly this. The other two ВІКНО keys,
`attendance.class.closed` and `collaboration.invited`, still express no deadline and still render no fact
block — omitted, not filled with an invented row, per the rule below.

**5 · ЧЕРГА** — *a duty with a clock someone else set.* Legal and financial obligations. No fact block:
the facts live in the queue the letter points at, and duplicating them into the letter creates a second
copy that goes stale the moment the queue moves. The prose already names the clock ("the law allows one
month"). Shares `--ouchre-ink` with ВІКНО, and differs from it structurally: ВІКНО has a fact block
holding a deadline, ЧЕРГА has neither.

**6 · ВІДМОВА** — *we could not do what you asked.* `--rose-ink`. **No CTA by rule**, not by absence:
there is no self-service remedy for a declined privacy request, and a button would imply one. The
postscript carries the actual next step, which is a human — "answer this message and a person will
help" — so the letter's action is *reply*, and the `Reply-To` header is the affordance (#4142).

The affordance is **conditional on a mailbox existing**: with no `Email__ReplyToAddress` configured the
letter carries no `Reply-To` and the postscript says a person will be in touch instead. One call decides
both, so the copy can never ask for a reply the message cannot receive — and that is the rule, not an
implementation detail: *the sentence and the header land together or neither does.*

## Mood → template key map

All 22 emails the product sends. Every key appears exactly once. Counts measured on `main`
2026-08-17: 18 keys in `SharedResource.resx` (42 entries = 18 Subject + 18 Body + 6 `.Body.Templated`)
plus 2 in `PublicResource.resx`. **Updated 2026-09-09 (#5502):** `privacy.export_requested` and
`privacy.deletion_requested` gained a `.Body.Templated` each (44 entries now: 18 Subject + 18 Body + 8
`.Body.Templated`) — the key count and the other four Templated bodies are unchanged. **Updated
2026-09-24 (#6126):** `attendance.host_registered_participant` added, with all three entries (Subject +
Body + `.Body.Templated`) — 19 keys in `SharedResource.resx` now (47 entries: 19 Subject + 19 Body + 9
`.Body.Templated`) plus the same 2 in `PublicResource.resx`. **Updated 2026-09-29 (#6553):**
`booking.participant_cancelled` added, with all three entries — 20 keys in `SharedResource.resx` now (50
entries: 20 Subject + 20 Body + 10 `.Body.Templated`) plus the same 2 in `PublicResource.resx`.

| Mood | Template key | Source | Notes |
|---|---|---|---|
| **1 КЛЮЧ** | `Email.PasswordReset` | `PublicResource` | carries its own absolute URL `{0}` |
| | `Email.ConfirmEmail` | `PublicResource` | carries its own absolute URL `{0}` |
| **2 ЗВЕРШЕНО** | `booking.confirmed` | Shared | facts: `{ClassName}`, `{When}`, `{Where}` — the table of details (DEC-337, #7625); no CTA by rule |
| | `payment.host_received` | Shared | facts: `{Price}`, `{Name}` |
| | `privacy.export_completed` | Shared | no facts |
| | `privacy.deletion_completed` | Shared | no facts |
| **3 РУХ** | `booking.host_notified` | Shared | facts: `{Name}`, `{ClassName}` |
| | `account.new_sign_in` | Shared | facts: `{Device}`, `{When}`, `{Way}`; CTA «Це не я» to «Безпека», where the other devices are signed out (D42-E5, #7626) |
| | `booking.host_cancelled` | Shared | facts: `{Name}`, `{ClassName}` |
| | `booking.host_seat_released` | Shared | facts: `{Name}`, `{ClassName}` |
| | `attendance.host_registered_participant` | Shared | facts: `{Name}`, `{ClassName}` — #6126, the roster analogue of the two booking-host keys above |
| | `booking.participant_cancelled` | Shared | facts: `{ClassName}`, `{When}`, `{Where}` (#7625); route resolves **from the notification** — #6553, the participant's own half of `BookingCancelled`, addressed to a Client or a venue-less booking's PlatformActor subject (DEC-119) rather than to the studio |
| | `platform.conversion_lead_captured` | Shared | facts: `{Name}`, `{Email}`, `{City}`, `{Discipline}`, `{SubmittedAt}` — but **no fact block**, see mood 3 |
| **4 ВІКНО** | `telegram.waitlist.promoted` | Shared | deadline is a parameter (`{DeadlineAt}`) since #4143; carries the fact block |
| | `attendance.class.closed` | Shared | no deadline expressed today |
| | `collaboration.invited` | Shared | route of **its own** (`/practitioner/collaborations`) rather than via the `booking`/`waitlist` catch-all — as, since #4135, the two `payment.host_*` keys also have |
| **5 ЧЕРГА** | `privacy.export_requested` | Shared | prose names the requester (`{Name}`, resolved as-of-now, degrading to "Someone" when the account no longer resolves) since #5502; still **no fact block** — the mood rule above, not an oversight |
| | `privacy.deletion_requested` | Shared | same as above (`{Name}`), same reason |
| | `privacy.export_pending_reminder` | Shared | |
| | `privacy.deletion_pending_reminder` | Shared | |
| | `payment.host_over_settled` | Shared | facts exist (`{Price}`, `{Name}`) but the mood suppresses the block — the unresolved credit lives in the order, not the letter |
| **6 ВІДМОВА** | `privacy.export_rejected` | Shared | |
| | `privacy.deletion_rejected` | Shared | |

The six `nudge.*` keys in `NotificationTaxonomy` are **not** in this map and must not be given one:
they carry no `Email.*` resx entry at all and are in-app only by design. Resolving one for email throws
`notification.email_template_missing`, which is the correct behaviour and not a gap to fill.

## The CTA is conditional on a destination that half the keys do not have

**Measured on `main` after #4139, and this is the single most consequential fact for #4124:**
`NotificationTarget.Resolve` returns `null` for **10 of the 20** Shared keys — every `privacy.*`,
`platform.*` and the pre-existing `attendance.class.closed` mail (this table has never carried
`attendance.occurrence_needs_closing`/`_escalation` — both have `Email.*` entries and are null too, but
were absent from this table before this change and stay absent now; not this change's gap to close). The
other **10** resolve: `booking.confirmed` and `telegram.waitlist.promoted` (→ `/me/feed`),
`collaboration.invited` (→ `/practitioner/collaborations`), the two `payment.host_*` (→
`/me/feed?group=payments`), and five keys that resolve **from the notification, not from the key** (below)
— the three `booking.host_*`, `attendance.host_registered_participant` (#6126, reuses
`NotificationTarget.ForBookingHost` exactly as its booking-host siblings do), and `booking.participant_cancelled`
(#6553, stores `/me/event/{slotId}` or `/me/feed` the same way `booking.confirmed` does). The 2 auth mails
bypass the resolver and carry their own absolute URL.

So **12 of 22 letters have a destination**. Fewer *render* a button: moods 2 and 6 forbid the CTA by
rule whatever the resolver says, which removes `booking.confirmed` and `payment.host_received`, so
**10 of 22 letters actually carry one**. Both numbers are worth holding — the first is what the plumbing
supplies, the second is what the reader sees, and they are not the same question.

**The signature #4124 must call is `Resolve(key, storedTarget)`, not `Resolve(key)`.** For the booking
trio the key-only overload still answers `null` — correctly, because it is the answer for a row written
before #4139, which carries no target and from which none can be recovered. A letter renderer that asks
the key alone would silently drop the button on exactly the three letters this fixed, and the letters
would look identical to the ones that never had a destination.

### Why the booking trio's route had to be carried, and the payment pair's did not

#4132 gave the three `booking.host_*` keys `null` because `BookingHostRecipientResolver` sends them to
**either** the slot's linked instructor **or** the tenant's Host account, and *"those two people live on
different surfaces"* — naming `/practitioner/schedule` and `/admin/schedule`. **The conclusion is right
and the reason had already expired**, which is worth recording because the wrong reason is the more
memorable one. `/admin/schedule`, `/admin/bookings` and `/admin/payments` are **not screens**: the
`/admin/*` fold (epic #2473) turned each into a redirect to a feed group, and `FeedGroupPolicy` grants
«Бронювання», «Заняття» and «Оплати» to **Teacher OR Host alike**. Read that far — as #4135 first did —
and a static group route looks correct for both.

**The surfaces differ by SCOPING MODEL, not by path**, and that is what survives:

- the linked instructor's «Розклад» is **actor-scoped and crosses tenants** — `GetTeacherFeedHandler`
  resolves `GetByLinkedActorIdsAsync([actorId])` with no tenant filter and returns each slot's own
  `TenantId`. A collaborating practitioner has their **own** tenant; this is exactly why
  `/practitioner/schedule` survived the fold as a real page while `/admin/schedule` did not.
- the Host's «Бронювання» is **tenant-scoped from the viewer's own `tenant_id` claim**
  (`DefaultActiveFeedStore` → `_bookings.GetAsync(tenantId)`).

So no one group id serves both. Pointing a collaborator at «Бронювання» shows them **their** studio's
bookings, not the one they were told about; and a recipient with no tenant claim gets no cell at all,
whereupon `FeedPage` falls back to «Актуальне» — the student surface, silently. Both are the defect
#4132 was filed for, re-entering through a different door.

**#4139 stopped asking the key.** `BookingHostRecipientResolver` now reports *which* branch answered, the
dispatching handler turns that into a route and writes it onto the notification
(`NotificationParameterKeys.TargetRoute`), and every reader — the in-app card and the letter CTA alike —
uses what the row carries. So one template key produces two destinations, which is what it always needed
to do and what no per-key table can express:

- linked instructor → **`/practitioner/schedule`**, the one studio surface that is actor-scoped and
  cross-tenant (it reads the `PlatformActorId` claim and asks for every tenant the actor collaborates
  with), so a practitioner in their own tenant still reaches the studio's slot;
- tenant Host → **`/me/feed?group=bookings`**, tenant-scoped, and on this branch the notification's tenant
  *is* the recipient's.

Neither can land on «Актуальне»: the instructor's route is not a feed group at all, and the Host's is a
cell they hold by definition. A row written before #4139 has no stored target and still resolves to
`null` — the letters already sent are not retroactively fixable, and a dead end costs the reader less
than a wrong destination.

**The two `payment.host_*` keys never had two recipients to choose between**, and that is why they could
be fixed here. `PaymentHostNotificationHandler` and `OverSettledOrderHostAlertHandler` both address
`ITenantHostResolver.ResolveHostActorAsync` — the tenant's Host account, never an instructor — so the
recipient's tenant **is** the notification's tenant, which is precisely what the tenant-scoped «Оплати»
cell needs. They had been swept into a "needs a recipient-aware resolver" argument that was never true
of them.

One consequence that outlives this paragraph: **a `/me/…` route is not a student surface by itself — the
`?group=` decides the audience.** The bare `/me/feed` the `booking`/`waitlist` catch-all hands out still
is one, which is why the host keys are matched above it. `NotificationTargetTests` enforces the
distinction against `FeedGroupPolicy` rather than against the `/me/` prefix, which is what it checked
before.

Of the 6 Shared bodies ending in *«Деталі — у FlowOS»* / *"See the details in FlowOS"* — the four
`booking.*` and the two `payment.*` — **all six now resolve**: `booking.confirmed` and the payment pair
from their key (#4135), the `booking.host_*` trio from the row (#4139). No body in this set promises a
destination the letter cannot carry. (Several other bodies point at FlowOS in
their own words — *«Відкрийте чергу запитів приватності у FlowOS»*, *"Open FlowOS to accept or decline"*
— and the `privacy.*` ones have no route either: **which surface is the privacy queue for a host**
remains open, `/platform/privacy-requests` being platform-staff, not tenant-facing. Counted precisely,
because an earlier draft of this spec said "17 of 18" and was wrong by an order of magnitude.)

The rules that follow from this, none of which are optional:

- **The CTA block is conditional on `NotificationTarget.Resolve(key, storedTarget)` returning non-null**,
  where `storedTarget` is the notification's own `TargetRoute` (#4139). A mood's table entry saying "when
  resolvable" means exactly this. A mood must never hard-require a button that the plumbing cannot supply,
  and must never re-derive a destination the dispatching handler already decided.
- **When there is no destination, the block is omitted — not rendered disabled, not rendered as a bare
  `https://flowos.ua` link.** A button to the front door is worse than no button: it costs the reader
  a click to discover the letter could not tell them where to go.
- **Do not invent routes in this spec's name.** Extending `NotificationTarget` is real work with a real
  question behind it (which surface *is* the privacy queue for a host?), and it belongs in its own
  issue, not smuggled in as a template detail.
- **A `?group=` route must name a group `FeedGroupPolicy` actually grants to the recipient's facet, and
  ungated.** A group behind the Pro entitlement (`FeedRole.Orders`, `Products`, `Achievements`) is not
  built at all for a non-Pro studio, so a letter pointing there is a dead link that is indistinguishable
  from a working one — which is why `payment.host_over_settled` goes to «Оплати» and not «Замовлення»,
  though its subject is an order.
- One CTA per letter. Never two. §3's *one primary action per surface* holds here unchanged.

### The filled CTA — the one law email breaks

§3 is unambiguous: **no fill.** Primary action is take-*coloured text*, normal weight, no glow, no
underline. The letter breaks it, once, and the argument has to be stated because a future reader will
otherwise "fix" it back:

§3's unfilled key works because the app supplies three other affordance channels — `:hover`, the
sunken `--key-press` on touch, and the alive line. **Email supplies none of them.** There is no hover
in a mail client, no press state, no CSS transition worth relying on; Outlook's Word engine renders no
`border-radius` and inconsistent `text-decoration`. A take-coloured run of text in a letter is, to the
reader, a slightly green sentence. It is not identifiable as a target, and its 48px hit area is
invisible.

So: **one filled cell, and it is the only fill in the entire design system.** Bounded — one per letter,
never on a fact row, never on the footer, never a second "secondary" button beside it.

| Property | Value | Why this value |
|---|---|---|
| background | `--take-dark` = `#6e8c4a` light / `#9bb872` dark | **Not `--take`.** `design-tokens.md` → *Added tokens*: `--take` behind `--ink-on-take` text is 3.7:1 in light and fails AA; `--take-dark` clears 4.5:1 in both themes (#3393). |
| text | `--ink-on-take` = `#181712` (both themes) | The sanctioned pair. |
| size | ≥ 48 × 48px hit area, 16px text, 14px × 28px padding | §1 primary-CTA floor, and 16px avoids iOS auto-zoom on the landing page after the tap. |
| radius | `--r-md` 11px | Degrades to a square in Outlook. Accepted — a square filled cell is still a button. |
| markup | a `<table>` cell with `bgcolor`, containing an `<a>` that fills it | The "bulletproof button": the `bgcolor` attribute is what survives the Word engine. |

## The fact block

A tone step (`--paper-1`), not a card and not a bordered box — law 2 holds, and it holds here because
solid cell backgrounds are the one thing email renders reliably.

| Element | Token | Notes |
|---|---|---|
| Block background | `--paper-1` `#eee5d3` / `#201d17` | One step up the ladder from the letter's `--paper` |
| Row separator | `--line` `rgba(42,38,32,.10)` / `rgba(235,226,207,.08)` | 1px, between rows only — never around the block |
| Label | `--sumi-3` `#6a6153` / `#9a917f`, 13px `--sans` | The muted rung that **carries text** — never `--sumi-4`, which is 1.78:1 and clears nothing (design-tokens.md #3571) |
| Value | `--sumi` `#2a2620` / `#ebe2cf`, 16px | Full contrast: this is content |
| **Numeric value** | `--num` `'Golos Text', system-ui, sans-serif` + **`font-variant-numeric: tabular-nums`** | Prices (`{Price}`) and timestamps (`{SubmittedAt}`) align on the decimal down the column. Falls back to the system numeric face when the webfont does not load, which is most of the time — `tabular-nums` is honoured by system-ui in every modern client and is the half that actually matters. |
| Deadline value (ВІКНО only) | `--ouchre-ink` `#7e4e23` / `#d19a60` | The single sanctioned accent outside the eyebrow |

**The table of details (D42-E1, DEC-337, #7625).** The block is also the letter's *what, when, where* — a
participant's letter opens with it. Rows come from the notification's own parameters, in this order: `{ClassName}`
(what), `{When}`, `{Where}`; the sum (`{Price}`, a Numeric row) and a payment number follow where a key carries
them. A row whose parameter is absent is left out, not printed empty. It is wired for `booking.confirmed`,
`booking.participant_cancelled`, `booking.reminder.upcoming` and the three class-moved keys — every key whose
`.Body.Templated` already states those facts in a sentence, which is the test for a fact block. The payer's own
«Оплату отримано» letter (the one the board `MailReceipt` draws, with the sum and the payment number, and the
sentence that it is not a fiscal receipt — D42-E3, D30-K9) has no key on `main` yet; it arrives with D50-S1 and
needs only its parameters and its resx to get this block.

Rows are label-left / value-right on ≥ 480px and stack label-over-value below it. The five-row
`platform.conversion_lead_captured` block is the width stress case; the two-row `payment.host_received`
block is the common one.

## Tokens

The letter carries **no CSS custom properties**. Outlook resolves `var()` to nothing and renders the
element unstyled, so every value below is written as a literal hex in the markup, twice — once inline
for light, once in the dark override block.

Values are the **`radzen-theme.css` literals**, which `design-tokens.md` itself names as the source of
truth when the two disagree.

| Role | Light | Dark |
|---|---|---|
| Page behind the letter | `--paper-deep` `#dccdb2` | `#12100c` |
| Letter plane | `--paper` `#e8ddc8` | `#181712` |
| Fact block | `--paper-1` `#eee5d3` | `#201d17` |
| Headline / values | `--sumi` `#2a2620` | `#ebe2cf` |
| Prose | `--sumi-2` `#574f43` | `#aea48c` |
| Labels / footer / postscript | `--sumi-3` `#6a6153` | `#9a917f` |
| Hairline | `--line` `rgba(42,38,32,.10)` | `rgba(235,226,207,.08)` |
| КЛЮЧ · ЗВЕРШЕНО accent | `--take-ink` `#495e30` | `#95af71` |
| РУХ accent | `--wave-ink` `#425669` | `#96a9bc` |
| ВІКНО · ЧЕРГА accent | `--ouchre-ink` `#7e4e23` | `#d19a60` |
| ВІДМОВА accent | `--rose-ink` `#903d29` | `#d58c79` |
| CTA fill | `--take-dark` `#6e8c4a` | `#9bb872` |
| CTA text | `--ink-on-take` `#181712` | `#181712` |

> **`--rose-ink` is the one row where `design-tokens.md` is wrong.** That doc lists `#a3452e` light /
> `#cf7d68` dark. `radzen-theme.css` has `#903d29` / `#d58c79`, and its own comment records the two
> documented values as the **measured failures** that forced the retune (`#a3452e` at 4.01:1 on the
> live `.auth-error` pair; `#cf7d68` at 3.98:1 on `--rose-lo` over `--paper-3`). Taking the token doc
> at face value here would have shipped a letter in a rejected value in both themes. Tracked separately
> — see *Discrepancies*.

### Type

`--sans` and `--display` are named first and **will not load**. Webfonts are blocked or ignored by Gmail's
web client, Outlook desktop and most of the rest, so the letter declares the washi stack and accepts
the fallback rather than shipping an `@font-face` that works in two clients and adds weight in twenty.

- Headline: `'Cormorant Garamond', Georgia, serif` — Georgia is present nearly everywhere and is tonally
  close enough that the letter still reads as ours.
- Body and labels: `'Golos Text', system-ui, -apple-system, 'Segoe UI', sans-serif`.
- Numerics: `'Golos Text', system-ui, sans-serif` with `font-variant-numeric: tabular-nums`.

Body text is **16px and never smaller**, per the mobile floor. The 11px eyebrow and footer are the two
exceptions and both are non-content chrome.

## Dark mode

- `<meta name="color-scheme" content="light dark">` and `<meta name="supported-color-schemes" content="light dark">`
  in the head, so clients that respect the declaration stop force-inverting.
- The **light palette is the inline default**. It renders in every client including the ones that
  ignore everything below.
- **One** `@media (prefers-color-scheme: dark)` block in a single `<style>` element in `<head>`,
  overriding only the colours in the table above.
- Gmail's web client strips `<style>` in some forwarding paths and applies its own inversion; Outlook.com
  rewrites colours outright. **This is accepted, not fought.** A letter that survives inversion legibly
  is the goal; a letter that pixel-matches in all twenty clients is not achievable and chasing it
  produces the hack-stacked markup this spec exists to avoid.

## The wordmark is a PNG

`FlowWordmark` is inline SVG with `currentColor`. **Inline SVG does not render in Gmail, Outlook desktop,
or Yahoo** — it is one of the most reliably broken things in email. So the letter uses a raster mark:

- Rendered from the эталон [`../FlowWordmark/brand/wordmark-mono.svg`](../FlowWordmark/brand/wordmark-mono.svg),
  cropped to the component's live `viewBox 155 205 730 260` (aspect 2.81:1) — not the file's full
  `0 0 1024 672` frame, which carries padding the component does not show.
- Displayed at **140 × 50 CSS px**, shipped at **280 × 100** for 2× displays, with explicit `width` and
  `height` attributes (Outlook needs them) and `alt="FlowOS"`.
- **Two files, because `currentColor` cannot travel.** The SVG flips theme by inheriting ink; a PNG
  cannot. So: one mark in `--sumi` `#2a2620` for light, one in `#ebe2cf` for dark, swapped by the dark
  media block. A single mid-tone mark that "works on both" was considered and rejected — it is the
  brand mark, and a compromise tone is visibly wrong on both backgrounds.
- Hosted at an absolute `https://` URL on the app's own origin. **Not** a `cid:` attachment (breaks
  webmail previews and inflates every message) and **not** a data URI (Gmail strips them).

**Neither PNG exists yet.** #4124 produces them; this spec names the geometry and the two ink values so
that the producing task has no decision left to make. Do not read this section as describing an existing
asset — that inversion is precisely the defect #4127 was filed against.

## Production-markup rules the mockup deliberately does NOT follow

`mockup.html` is a **design render for a browser**, and it is written the way the other 72 mockups in
this folder are written — semantic divs, a `<style>` block, CSS custom properties, inline SVG. **None of
that is legal in the shipped letter.** The mockup shows what the letter must look like; this section is
what it must be built from. Where they disagree, this list wins.

| The mockup does | Production must do | Because |
|---|---|---|
| `<div>` layout with flexbox | **`<table role="presentation" cellpadding="0" cellspacing="0" border="0">`** nesting, every cell width explicit | Outlook 2016–2021 renders through Word, which supports neither flexbox nor grid. `role="presentation"` keeps the layout tables out of the screen-reader table semantics. |
| A `<style>` block with classes | **Inline `style="…"` on every element** | Gmail's clipping, Yahoo and several mobile clients strip or partially strip `<head>` CSS. The only styles guaranteed to arrive are attribute-level. |
| CSS custom properties (`var(--paper)`) | **Literal hex, written twice** (light inline, dark in the media block) | Outlook resolves `var()` to nothing and renders the element unstyled — a white-on-white letter, not a degraded one. |
| Inline `<svg>` wordmark | **`<img>` pointing at an absolute-URL PNG**, `width`/`height` attributes, `alt="FlowOS"` | § *The wordmark is a PNG*. |
| Both themes via `[data-theme]` on a toggle | **One `@media (prefers-color-scheme: dark)` block** in `<head>`, the only `<style>` in the document | There is no toggle in a mail client. This is the single sanctioned exception to the inline-only rule above, and it is why the light palette must be the inline default. |
| Relies on default margins | **`margin:0` on every block; spacing via cell padding** | Clients reset margins differently and `<p>` margins are the classic source of a letter that is airy in one client and cramped in the next. |
| Web fonts assumed | **System stack, no `@font-face`** | § *Type*. |
| Rounds the letter plane (`--r-lg` 14px) | **Square plane** | Added in #4124 as a recorded decision rather than a silent divergence. Outlook's Word engine renders no `border-radius` at all, so the corner is square there whatever we write — and unlike the CTA, where the radius is decoration on a shape the reader must recognise as a target, the plane is *identified by its tone step*, which law 2 already carries in every client. The one place a radius would actively cost something is here: the mood rule and the footer hairline are full-bleed, and a table cannot clip them to a rounded corner, so a rounded plane means two 1px lines overhanging it in exactly the clients that honour the radius. |
| No preheader | **A hidden preheader div** as the first element in `<body>` | The inbox preview line is otherwise filled with whatever text comes first — here, the wordmark's alt text. |

The CSP rule that forbids inline `style="…"` (`InlineStyleCspGuardTests`, canon §11) scans
`src/Web/FlowOS.Web/Components/**` — `.razor` surfaces served to a browser under our `style-src 'self'`
header. **It does not reach this template**, which is a string composed server-side and rendered by a mail client under no
CSP of ours. The guard must not be extended over the email template, and the email template must not be
written as a `.razor` component to "reuse" app styling — those are the two symmetric mistakes available
here.

## Accessibility

- `<html lang="uk">` / `lang="en"` set from the resolved culture — the resolver already knows it, and a
  screen reader mispronouncing Ukrainian prose as English is the failure mode.
- Every layout table carries `role="presentation"`. The fact block is the one **real** table and keeps
  its semantics, with `<th scope="row">` on the labels.
- The CTA is an `<a>` with real link text — never "click here", never an image of a button. Its text is
  the action ("Задати новий пароль"), not the destination.
- AA in both themes for every text/label pair in § *Tokens*; the values are chosen from the measured
  set and the two rungs that fail AA (`--sumi-4`, bare `--take` under `--ink-on-take`) are excluded by
  name above.
- Mood is carried by a **word** (the eyebrow) as well as an ink — never by colour alone. This is §4's
  status rule; it matters more here, because forced-inversion clients will change the ink and cannot
  change the word.
- The letter must be fully comprehensible with images disabled: the wordmark is the only image, and the
  `alt` carries the brand name.

## The footer, the Subject and the sender (D42-E1, E2, K-E1, K-E2 — DEC-337, #7625)

- **Footer, two blocks.** First *why this letter arrived* (the sender's identity, the reason, the preference link
  where the category allows one). Then *who is behind it*: the operator's legal name with its registration number
  (`РНОКПП …` — the operator is a ФОП), the address, and the privacy-policy link — read from `PricingCatalogueOptions.Merchant`, the same
  `Pricing:Merchant` that `/contacts` and `/pricing` read, so a requisite is edited in one place (DEC-327). A value
  that is not configured leaves its line out — never a placeholder. Every letter carries the block, the auth mails
  and the digest included.
- **Subject = the heading + the subject of the matter.** The message's `Subject` header is «{heading} · {class},
  {when}» (`EmailLetterSubject`); the letter's own headline stays the heading alone. The class is not said twice
  when the template's own subject already names it, and a line break in a typed class name is flattened so the
  header stays acceptable to `MailMessage`.
- **Sender.** The display name is «{Простір} через FlowOS» for a letter of a space's own matter (the
  `booking.`, `class.`, `attendance.`, `payment.` and `telegram.waitlist.` families — `SpaceSender`), «{викладач}
  через FlowOS» for a class with no space (DEC-366), and the platform's own name for security, documents and data.
  The address stays `no-reply@flowos.ua` and `Email:ReplyToAddress` has **no default** — a fabricated Reply-To would
  be the same broken promise one header lower.
- **Eyebrow.** The board's eyebrow «Простір Дихання · оплата» is not applied: the eyebrow here is the mood's word
  (ratified #5892), which a forced-inversion client cannot change and so carries the mood where colour cannot. The
  name of the space reaches the reader through the From name and the table.

## Composition

- **Composed by:** the Notifications module, server-side, at dispatch. Consumers: `EmailNotificationDispatchWorker`
  (per-item), `DigestDispatchWorker` (batched), `PasswordResetMailer` and `EmailConfirmationMailer` (the
  two auth mails, which do not go through `IEmailTemplateResolver`).
- **Composes:** nothing. It is a leaf template.
- **The digest is a container, not a seventh mood.** `DigestDispatchWorker.ComposeDigest` joins N
  resolved templates into one message. In the shell that becomes: one letter, one wordmark, the digest's
  own headline (`Notifications.Digest.Header`, `{0}` = item count), then N stacked entries each reduced
  to **eyebrow + subject + body** — no per-entry wordmark, no per-entry CTA, no per-entry fact block.
  A digest's own mood is always **РУХ**, whatever its contents: it reports that things moved and asks
  nothing. Per-entry CTAs are explicitly out — N buttons in one letter is N primary actions, which §3
  forbids for the reason it always does.

## Discrepancies / backlog

Found while writing this spec, all measured on `main` at 2026-08-17. None are fixed here — a canon spec
records what is true and names the work; it does not quietly repair the code it describes.

1. **`design-tokens.md` documents the rejected `--rose-ink` values** — `#a3452e` / `#cf7d68` against the
   live `#903d29` / `#d58c79`, with `radzen-theme.css`'s own comment recording both documented values as
   the measurements that failed AA. The doc is the one a builder is told to read; it is currently the
   less accurate of the two. **File as a bug against `design-tokens.md`.**
2. **Copy promises a destination the plumbing cannot supply.** 6 of 18 bodies end in «Деталі — у
   FlowOS»; **#4135 closed the two `payment.host_*` and #4139 the three `booking.host_*`** (the latter by
   carrying the destination on the notification rather than deriving it from the key — see *The CTA is
   conditional…*), so this half is **closed**. Separately the `privacy.*` bodies say «Відкрийте чергу запитів приватності у FlowOS»
   with no tenant-facing queue to point at (`/platform/privacy-requests` is platform staff). Either
   those surfaces are reachable or the copy stops promising — a product decision, not a template one.
3. ~~**`NotificationTarget` sends host-facing booking mail to `/me/feed`.**~~ **Filed as #4132 and fixed**
   — the three keys were taken off the `_ when templateKey.Contains("booking")` catch-all. #4135 then
   confirmed they must stay `null` until dispatch stores the destination, and routed the two
   `payment.host_*` keys to «Оплати»; **#4139 stored it**, and the trio now resolves per-row. The
   catch-all itself is still there and will sweep up the next
   `*.host_*` key added below it; that class is what `NotificationTargetTests` guards.
4. ~~**`telegram.waitlist.promoted`'s two-hour deadline is hard-coded prose**, not a parameter.~~ **Filed as
   #4143 and fixed** — `WaitlistPromoted` now carries `PromotionExpiresAtUtc`, the notification handler
   formats it as `{DeadlineAt}`, and the ВІКНО fact block renders it in the accent ink.
5. ~~**No booking or class mail carries a date, a time or a place.**~~ **Closed by the table of details (#7625).**
   The templates produce `{When}` / `{Where}` today (`booking.confirmed` and five more) and the fact block
   now draws them. The original finding: a booking confirmation names neither
   when nor where the class is — which is, for a booking product, the most surprising thing in this
   inventory. (The one timestamp anywhere in the catalogue is `platform.conversion_lead_captured`'s
   `{SubmittedAt}`, which is when a *lead* was submitted, not when anything happens.) Out of scope for
   the shell; the fact block is ready for those rows the day the templates produce them.
6. ~~**`EmailMessage` has no `Reply-To`.**~~ **Filed as #4142 and fixed** — `EmailMessage.ReplyTo` is
   optional, `SmtpEmailSender` sets `MailMessage.ReplyToList` from it, and `EmailOptions.ReplyToAddress`
   supplies the mailbox. One call (`EmailLetterReplyTo`) decides both the header and which postscript the
   letter carries, so the sentence asking for a reply exists exactly where a reply is deliverable. **The
   header still needs a monitored mailbox configured per deployment** (`Email__ReplyToAddress`, no default
   — `deploy-env-reference.md`); unset, the letter falls back to «з вами зв'яжеться людина», which is the
   escape this entry originally named.
