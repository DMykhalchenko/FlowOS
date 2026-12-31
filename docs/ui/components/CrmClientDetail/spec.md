# CrmClientDetail — spec (folded)

| field | value |
|---|---|
| **Type** | `CrmClientDetail` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/CrmClientDetail.razor` |
| **Status** | **folded** → see [`FlowFeedItem`](../FlowFeedItem/spec.md) |
| **Board** | `canvas/StudentCard.html`, `canvas/DeskStudents.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |

CRM projection expanded (detail = same item expanded, §6).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## The card by the board (#8286, layer 7a) — supersedes the plate, the stats strip and the «Активність» fold below

The card is the board's (`StudentCard`, `DeskStudents`; D25-S1, D27-S6): **«Учень · ходить з <місяць>»** (the month of the first attended class; no visit, no «з») → the avatar and the name in the display face (32/1) with «Змінити» under it → the **primary pill** («Написати», or «Запросити в FlowOS» for a person with no account; only where wired) → the **rows** «Абонемент» (one per usable membership, the first is the one a booking draws from: «<план> · лишилось N» and «до <дата>»; «Разові» when there is none; an unlimited plan names the plan only, never «лишилось 0») and «Відвідування» («N» and «останнє <день>», from the attendance — absent for a person who never came, never a zero) → the dashed block **«Звідки в списку»** (the origin and the day the relationship began, and «обліковий запис FlowOS · дані простору, не викладачів» for a linked person; absent when the origin is unknown) → the **note**, labelled «бачать власник і адміністратори» → the foot **«Ще · Записати на заняття»**.

- **The foot is drawn from 1024px up**, and there the contextual dock is not (`DockContext.HiddenOnDesktop`, opt-in; the edit step keeps the dock — its keys are the step's). Below 1024px the dock carries «Назад · Записати» and the foot is not drawn. «Ще» discloses INLINE the other keys of the old plate, each only when wired: **Навчання** (`EnrolSheet`), **Внести** (`RecordPaymentSheet`), **Абонемент** (`/admin/memberships/new`), **Чек** (an online rail).
- **A status that is not «Активний»** is a quiet line beside the name (the board draws active people only); an active person has none.
- **Reaching the person (#7470, DEC-271, D25-S2/K4):** the card has NO «Контакт» section and shows **no e-mail at all, and no `mailto:`**. The only reach key besides «Написати» is **«Подзвонити»** (`tel:`), beside the primary pill, and it is drawn only when the person can be called: for a person WITH an account, when the phone is **disclosed** (`ClientCardFacts.PhoneDisclosed` is true — the same fact as «телефон розкрито» in the head) and the space holds a number; for a person with NO account (`StudentCardNoAccount`, «додано вручну»), when the space holds the number it typed itself. Not disclosed (`StudentCardNoContact`) or no number → no key, never a disabled one. Telegram is not shown (it mirrors notifications, D22-M1).
- **A row with «›» opens what it names (#13873, owner 2026-12-30, boards `StudentCard`, `DeskStudents`):** the whole row is a link with the chevron at its end. «Абонемент» → that membership in «Абонементи» (`/me/feed?group=memberships&item=<id>`), one per usable membership; «Наступне» → the class (`/me/event/<slot>`); «Оплати» → «Оплати» narrowed to this person (`?group=payments&payer=<client>&payer=<account>`, `me/feed/spec.md`); «Навчання» → the plan (`/admin/learning-paths/<id>`). «Відвідування» → the list of this person's classes in this space over the card (board `StudentCardVisits`, `StudentVisitsSheet`): newest first, by month, each row a link to its class, «прийшла / не прийшла / скасувала»; the count is of attended classes, the same number as on the row. A confidential class is absent, and of a teacher's own class held in this space's hall only the visit itself is read — never a miss or a cancellation. «Разові» has nothing to open, and a last payment older than the year that cell reads for one person would open onto nothing: both stay plain rows with no arrow.
- **Rows after «Відвідування» (layer 7b, `IClientCardFactsClient`):** each only when the person has it, never a placeholder. **«Наступне»** — the soonest non-cancelled, non-draft class of THIS studio after now: «<день> · <час студії>» and «<назва> · <зал>». **«Оплати»** — «останнє <сума>» and the day of the latest charge/cash row that was Completed/Accepted in this studio (refunds and pending rows are not «оплата»; the person's account rows are read too, cut to this studio by the payment's tenant). **«Навчання»** — the studio plan the person is on: its title and «крок N з M» (N = completed + 1), «пройдено» for a finished plan; a withdrawn one is not shown; **hidden for a person with no account** (D25-K6). A read that fails drops its own row, never the card.
- **Contact status in the head (#7466, D25-S1):** after «ходить з <місяць>» the eyebrow says «телефон розкрито» or «контакт не розкрито» — for a person WITH an account only (none for one without). «Розкрито» = the viewer holds an open `TeacherStudentEdge` to the person, the student shares the phone (and this edge's override leaves it on), and the account has a phone (`GetStudentContactForTeacherHandler` + the account; `ClientCardFacts.PhoneDisclosed`). A viewer with no edge, no phone, or a failed read gets «не розкрито» — never a wider answer than the student gave. Reading the permission writes no audit (DEC-153 item 3 audits a read that returns a contact).
- **The note (#7470, D25-S4/K3):** «Нотатка · бачать власник і адміністратори» is drawn and editable **only for the owner and the administrators of the space** (`ISpaceAuthority.IsOwnerOrAdminAsync`, DEC-257; today the Host accounts of the tenant). For anyone else the block is absent, and a save is refused on the server side of the circuit (`IClientNoteAccess`) — not a hidden button. A failed read of the permission hides the note (never a wider answer). The note is part of the person's data export (its own task, DEC-271 item 4).
- **Not built:** the arrows on the rows (none has a place to go yet).

## Content rule — FlowPlate grouped by intent (#6433, owner ruling 2026-09-27)

**Supersedes the flat five-key row described in the #4805/#5245 section below.** Five equal keys
(Написати · Абонемент · Записати · Оплата · На навчання) in a plate capped at 340px left each label
~52px at 10.5px/600 with no `nowrap` — «На навчання» wrapped, «Абонемент» sat on the edge — and a sixth
key («Чек», below) would have left ~40px. Shortening labels (#6338) treated the symptom; the owner ruled
the row itself was the defect: too many keys, all alike. The plate now holds **three intent keys**, two of
which disclose a **sub-row inline in the sheet body** — the detail-sheet form of component-canon §4
«Grouped actions» shape (a), ratified by the same ruling (see §4 and §6b there):

| Key | Kind | Sub-row (only the wired ones render) |
|---|---|---|
| **Написати** (primary tone) | acts directly | — |
| **Записати** | group | **Заняття** → `/admin/bookings/new?clientId=` (client locked) · **Навчання** → `EnrolSheet` (client locked) |
| **Оплата** | group | **Внести** → `RecordPaymentSheet` (money already taken, client locked) · **Абонемент** → `/admin/memberships/new?clientId=` · **Чек** → `/admin/payments/checkout?clientId=` (client locked) |

- **One group open at a time.** Tapping an open group's key closes it; opening the other group closes the
  first. The open key reads pressed (`--take-lo` tone, take ink) and carries `aria-expanded="true"`; the
  sub-row is a `role="group"` named after its key, placed directly under the plate, same key geometry,
  one step sunken. Opening a group is not an action on any aggregate — nothing is created until a sub-row
  key is tapped.
- **Chevron = "this key holds a group".** A group whose host wired only ONE of its actions shows no
  chevron and acts directly — a disclosure of one choice is a wasted tap. A group with none wired is
  absent. Never a dead key (#2067).
- **«Чек» is present only when the studio has a Connected online rail** — `PaymentProviderRail.IsOnline()`,
  the same predicate `CheckoutPage` gates its own form on and the feed's «Новий чек» uses (#5175, #6430).
  Absent, not disabled, otherwise.
- **«Абонемент» moved under «Оплата»** (owner ruling): issuing a membership is a sale. The label stays
  «Абонемент»; the record-payment sub-action is renamed **«Внести»** because «Оплата» is now the group's
  own name.
- **Labels are one short word and `nowrap`.** Three keys at the 340px cap give ~113px each; a sub-row holds
  at most three. A fourth sub-action is a canon question, not a wrap.
- **Host facet only**, unchanged — «Клієнти» is Host-gated (`FeedGroupPolicy`, #6299).

## Content rule — one empty glyph in the stats strip; Активність sits flush (#6890)

- **A stats-strip chip with nothing to report shows the em dash «—», and the same one for every chip.**
  «Останній візит» of a client who never visited used to spell the word «Ніколи» while «Залишок візитів» of a
  client with no membership showed «—» (#5733), so two empty states in one strip read as two different
  things. Both now render the one glyph, same size and weight as the value it replaces
  (`CrmClientDetail.EmptyStatGlyph`). `ClientCard.StatLastSeenNever` is removed from uk and en — no dead key.
- **«Активність» has no top rule of its own and no offset above it.** The block above (the FlowPlate wrap)
  already ends in a divider; `FlowAccordion`'s own hairline plus its 16px margin drew a second line floating
  28px under it with empty space over it. Chosen rule: **the block above owns the divider, the accordion draws
  none** — `.cc-section--fold` drops its top padding and the accordion's `border-top` / `margin-top` /
  `padding-top` inside this section. `FlowAccordion` elsewhere (CreateSlot) keeps its own hairline: there
  nothing above it draws one.

## Content rule — no-membership stated once, not by both the chip and the section (#5733)

#5608 turned the third stats-strip chip into a visits-left count so it would stop restating the
Абонемент section's "does this client hold one" fact — but only for a client that HAS a usable
membership. For a client with none, the chip still fell through to `ClientCard.NoMembership`
("Без членства"), and the Абонемент section's own empty state renders the identical string right
below it — the same restatement #5608 set out to remove, just moved to the other branch of the
same `switch`. The chip's null case now renders `—`: it is a "visits left" stat with nothing to
report, not a second assertion of the membership fact the section below already states once.

## Content rule — visits-left stat, not a restated membership status (#5608)

The third stats-strip chip used to restate the Абонемент section's own "does this client hold one"
fact a second time — a status label ("Активний"/"Немає абонемента") under an "Абонемент" heading,
directly above the Членство section saying the same thing again in different words. It now shows
**visits remaining on the same membership** the section marks as next (`Card.ActiveMembership`,
already the head of `UsableMemberships` in consumption order — see the memberships rule below), under
the `ClientCard.StatMembershipVisits` label. That label existed, unwired, since #1716 replaced the
original visits-remaining chip with the status restatement; this restores its original purpose instead
of adding a new one. `ClientCard.MembershipActive` is now unused. An unlimited membership shows
`ClientCard.MembershipUnlimited` ("Безліміт") here instead of `RemainingVisits`, which the Memberships
domain holds at 0 by construction for such a plan (`Membership.cs`) — never a real count.

**Label text — "Залишок візитів", not bare "Візити" (#5824).** #5608 fixed what the chip *shows*
(visits remaining on the active membership) but left the `ClientCard.StatMembershipVisits` label
text itself — bare "Візити" ("Visits") — reading as a second, duplicate visit count next to the
"Візити" chip immediately to its left (#6743: the left chip, once «Сесії», is now named «Візити»; the label here stays «Залишок візитів», which is what keeps the two apart). For a client with confirmed session history but no usable
membership, that ambiguity turned the chip's `—` into "the app lost this client's visit history"
instead of its intended "no membership to draw remaining visits from." The uk label is now "Залишок
візитів" ("Visits remaining"), matching the en resx's existing "Visits left" — the en string was
already unambiguous and is unchanged.

## Content rule — phone backfill on read, not only on link (#5608, extending #5503)

#5503 made `Client.Link` copy the actor's confirmed phone onto a blank `Client.Phone`, but only at the
moment `Link` runs — a client linked before that fix shipped, or whose account phone was confirmed only
afterwards, never receives it, since nothing re-invokes `Link` on an existing link. `CrmAdminClient.
GetClientCardAsync` now re-runs that same backfill (`BackfillClientPhoneCommand` → `Client.Link` again,
idempotent) lazily when it finds a linked client with a blank CRM `Phone` and a confirmed account
number, and reflects the backfilled number in that same card response. This is still copy-on-link, not
the read-through #5503 weighed and the owner declined (no live cross-module display, no ongoing
disclosure beyond what a fresh link would already persist) — only *when* the one-time copy happens
changes, from "at link time only" to "at link time, or lazily the next time the card is opened."

**Backfilled through `AccountPhoneKey`, not the raw Identity column (#5733).** A backfill copied
`user.PhoneNumber` verbatim, and that column is not guaranteed to already be E.164 — a write path
can land a value there without a leading `+`, and CRM's own `PhoneNumber.NormalizePhone` only
*preserves* a leading `+` that is already present, it does not add one. `CrmAdminClient` now runs
the account phone through `AccountPhoneKey.TryCreate` before handing it to
`BackfillClientPhoneCommand` (and before showing it on this same card read), so the CRM copy lands
in the same canonical form the account key defines rather than whatever spelling Identity happened
to be holding.

## Content rule — memberships (#3802)

The *frame* stays FlowFeedItem's (§6, Контекст/Суть/Подробиці). This section records only what the frame cannot: **how many** membership rows the detail shows, and **which** one it marks. Written spec-first here because `flowos canon CrmClientDetail` resolves to this file, so it is where the next reader looks.

A client may legitimately hold **several** memberships at one studio at the same time — the `(TenantId, ClientId)` index is deliberately not unique (owner ruling on #3642). Therefore:

- **Every currently-valid membership is its own row**, with its own remaining-visit count and expiry. Never collapsed to one, never summed into a combined total — the same rule `/me/profile` follows for the client's own view (#3744).
- **The row a booking would actually draw from is marked**, and "actually" is not a guess: it is whichever `GetUsableMembershipQuery` selects — earliest `ValidUntil` first (owner ruling 2026-07-20), tie-broken by earliest `PurchasedAt` (#3744). The card orders rows the same way, so the marked row is first.
- **Validity is asked of the domain, not inferred from the status string.** A membership can read `Active` and still be unusable today (outside its window, or exhausted); `Membership.IsValidOn` is the only authority. A card that filters on `Status == "Active"` shows an operator an entitlement the booking path will refuse.
- When the client holds none that are valid, the region says so rather than disappearing — "no membership" is an answer the operator needs (the client pays per class), not an absence.

**What this replaced, and why it mattered:** the card sorted `OrderByDescending(m => m.ValidUntil)` and rendered a single row — so it showed the **latest**-expiring membership while consumption draws the **soonest**-expiring. The operator and the booking path disagreed about which membership was in play, and any second membership was invisible entirely (#3802).

## Content rule — FlowPlate quick actions (#4805, extended #5245)

> **Layout superseded by *FlowPlate grouped by intent* (#6433) above** — the hand-offs below still hold;
> only their arrangement into one flat row does not.

The FlowPlate's «Записати» action (`OnBookClick`) is now wired: `ClientDetail` forwards it to a
navigation into `/admin/bookings/new?clientId={ClientId}`, which renders the client locked rather than
through `FlowClientPicker` — same shape as «Оплата»'s existing `RecordPaymentSheet` hand-off (#4797).

A fifth action, «На навчання» (`OnEnrolClick`, #5245), joins the plate: `ClientDetail` forwards it
to `EnrolSheet`, the client locked the same way. Full reasoning for why these five body actions are not
dock keys lives in [`DetailSheet/spec.md`](../DetailSheet/spec.md) → *Body handoffs are not dock keys*,
since the family's dock-vs-body law is documented there, not per member.

Its label is held to the same one-line weight as its four siblings (1–2 short words): the earlier
«Записати на план навчання» wrapped across three lines in the plate's fixed-width key (#6338).

## Content rule — verified contact channels (#4789)

The Контакт section shows email and phone as plain text today. This turns the value itself into a
**contact action** (`mailto:`/`tel:` link; Telegram is a plain fact since #7961, never an action), but only when the platform
holds affirmative proof of that channel — an unverified channel stays exactly the plain text it is today:

- **Email** — the email text becomes a `mailto:` link when `ClientCardModel.IsEmailConfirmed` is true
  (the client's `FlowOSUser.EmailConfirmed`, ASP.NET Identity's own field); otherwise plain text, unchanged.
  **No email, no row (DEC-133, #5894)** — a client who booked with a phone-keyed account has no email at
  all; the row is omitted, exactly as the phone row already is when there is no phone.
- **Phone — `tel:` renders whenever a phone number exists, verified or not (owner ruling, 2026-09-06,
  #5232).** This **narrows** the 2026-08-30 ruling below; it does not overturn it — see the dated note
  right after this list for what changed and why. `ClientCardModel.IsPhoneVerified` is no longer read by
  this row's rendering; the field is kept (still resolved, still correct) because deleting it moves the
  UserManager composition in `CrmAdminClient.GetClientCardAsync`, which is out of this additive change's
  scope, not because it drives anything today. The row itself still only renders when
  `!string.IsNullOrWhiteSpace(Card.Phone)`.
- **Telegram — information only (owner, 2026-10-17 23:30, #7961).** Telegram is a mirror of notifications
  (D22-M1) and the manual send by channel is gone (D22-Q5), so the row is a **fact, not an action**: it renders
  when `ClientCardModel.IsTelegramConnected` is true (an Active `TelegramIdentityBinding` for the client's linked
  actor), reads «Telegram», and does nothing on click — no button, no link, no callback, and it is **not**
  gated on `OnMessageClick`. The card's one action is «Написати» (the FlowPlate key); two keys leading to the
  same conversation confuse. A client with no Telegram connected gets no row at all.
- **Email is unchanged.** `IsEmailConfirmed` still gates the `mailto:` link exactly as the 2026-08-30
  ruling describes — #5232's owner request named phone and Telegram only.
- **The 2026-08-30 ruling still stands for Telegram and email: an unverified/unconnected channel there
  renders NO action, never a disabled button, never an "invite to connect" affordance.** #5232 changed
  only the *predicate* phone's `tel:` link is gated on (existence, not verification) — the ruling's own
  reasoning (no dead button, no new "connect" product surface invented here) is untouched, and still
  governs Telegram and email exactly as written.
- **`Client.LinkedActorId` no longer gates the phone action.** It still gates `IsEmailConfirmed` and
  `IsTelegramConnected` — an unlinked (walk-in/staff-entered) client has no `FlowOSUser`/`PlatformActorId`
  to check either against, so those two stay `false`. Phone is different: the number itself is captured
  directly on `Client` regardless of any linked account, which is exactly why gating its *display* on an
  unrelated account-linking fact was the reported defect — most of a studio's clients are exactly this
  case (walk-in, no platform account, a phone number on file).
- The Telegram row takes no callback: since #7961 it is a fact line, so the earlier reuse of `OnMessageClick`
  for it (#1631) is gone and the row is not gated on that delegate.
- **Composition happens in the Web layer, not the CRM module** — `CrmAdminClient.GetClientCardAsync`
  resolves `EmailConfirmed`/`PhoneNumberConfirmed` via `UserManager<FlowOSUser>` and Telegram connection
  via `ITelegramIdentityBindingRepository.FindActiveByActorIdAsync` (a **read-only** query — deliberately
  not `ITelegramConnectClient.GetAsync`, which mints a fresh one-time invite code as a side effect on every
  call when not connected; a card view must never issue Telegram invite codes as a side effect of being
  opened). CRM's own domain/commands are untouched.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) **for the head only** — the decision this sheet needed (the issue: «a form is not a fact row, so the grammar may apply only to the read-only part»).

- **Applies:** the client's **status** («Активний» / «Неактивний» / «Заблокований») was a filled chip beside the name; it is now an **outlined badge** (**ok** Active, **term** otherwise) — **top right of the head** (#6743, owner review 2026-10-01; #6726 had put it under the hero), with the membership badge(s) under it (next section).
- **Does not apply, and why:** the stats strip (a figure and its caption, a dashboard shape), the `FlowPlate` quick actions (controls), and the sections «Активність» / «Контакт» / «Нотатка». The sections are *headed lists*: the left cell of a membership row is a plan name (content, not a caption label), activity is a list of bookings, and contact rows are controls that keep their icon (grammar rule 3). Turning those into caption-label fact rows would uppercase a plan name and erase the section structure the sheet is built on.

## Head badges, collapsed activity, no trust line (#6743, owner review 2026-10-01)

- **The head's right-top column** (`.cc-hero-side`, right-aligned, `align-self: flex-start`, ≤ 45% of the head so the name keeps its ellipsis): the **status badge** first, and **under it the membership badge(s)** — **the «Членство» section is removed**. One outlined badge (`.cc-badge--plan`, `--sumi`) **per usable membership, in the module's consumption order**, so the first is the one a booking draws from (#3802 is unchanged: every membership is its own, never collapsed, never summed). A client with none shows one muted badge **«Без абонемента»** (`.cc-badge--none`, `--sumi-3`) — «holds none» is still an answer the operator needs (#3802). The badge is the plan's **name only**: remaining visits stay in the third stat («Залишок візитів», #5608); the per-row «valid until» is no longer shown on the sheet.
- **«Сесії» → «Візити».** The first stat's caption (`ClientCard.StatBookings`, uk) is now «Візити» (en «Visits»). The third stat stays «Залишок візитів» (#5824).
- **«Активність» is a collapse** — `FlowAccordion` (`−`/`+`, the canon's one collapse vocabulary, §4a), **closed by default**: the «Відвідано занять» count row and the recent-bookings list are detail, and the count restates the «Візити» stat above.
- **The trust line is removed** («Довіра приватна: без чисел і не показується клієнтам.», `ClientCard.TrustPrivate`/`TrustAria`). The invariant itself stands — the card never shows trust — it just no longer announces it.

## Avatar (#6738)

The head shows the client's **face** when they have a linked platform account and a photo, and the **letter circle** otherwise. `ClientCardModel.AvatarRef` is the media ref, resolved in `CrmAdminClient` through `IPersonAvatarClient` (the same person-level face the feed rows use, #2681) and rendered as `FlowAvatar` at 52px from `/media/{ref}`; it is read only for a linked, non-erased client, and a failed lookup falls back to the letter circle rather than failing the card (the face is decorative).

## «Написати» since #7450 slice 3 (owner, 2026-10-17)

`OnMessageClick` no longer opens a send form: it takes the host to a new conversation with the client — `/me/notifications/c/new?with={LinkedActorId}&as={tenant}` — or to the existing thread of the pair. It is wired **only for a client with an account** (`LinkedActorId`, D24-K3), so for the rest the FlowPlate «Написати» key does not render: there is no fallback channel. The Telegram row no longer shares the callback (#7961, owner 2026-10-17 23:30): it only shows that the client has Telegram connected; the message reaches the person through the channels they have. The send sheet (`SendNotificationSheet`) and the manual send through a channel are removed.

## The phone's measures (#8286 layer 8, board `StudentCard` · `StudentCardNoContact`)

Below 1024 px the card keeps its sheet (§6b) and takes the phone board's measures: the name 26 px, the key of a row 92 px, a row's value and its small line one 15 px line joined by « · » («8 занять · залишилось 2 · до 30 жовт.»), «Написати» as wide as the column. «Подзвонити» is not drawn yet (#7470 — a phone not disclosed shows no call button); «телефон розкрито» / «контакт не розкрито» is the eyebrow's second part (#7466).
