# NotificationsSettingsBody — spec

Board: `canvas/NotifSettings.html`, `canvas/QuietHours.html`, `canvas/PushAsk.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `NotificationsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/NotificationsSettingsBody.razor` |
| **Status** | **live** — the «Сповіщення» category body of the settings surface |
| **Archetype** | Settings (page-canon §5a) — inline-saving line-rows, no dock |
| **Canon** | page-canon §5a (settings, inline-save rows) · component-canon §4a (`AssistRow` line-rows) · blueprint `notifications-ux.md` §Communication Preferences |

## Purpose

The self-service communication-preference editor: **where** a person's notifications go (the delivery
rows) and **which** ones they receive (the preference rows). It is the only preferences editor in the
product — the old `/admin/notifications/preferences` matrix was orphaned by the `/admin/*` fold and deleted
(#2799).

## Layout — category × channel, honestly (#2860)

The blueprint asks for a **category × channel matrix** (`notifications-ux.md` §Communication Preferences).
Today every notification type is delivered on **exactly one** channel (booking/waitlist → Telegram,
collaboration → Email), so a full 2-D grid would be almost all empty cells. The honest rendering of the
same intent is **category-grouped rows, each carrying its own delivery channel** — a column collapses to a
per-row channel label until a type becomes deliverable on more than one channel, at which point the row
grows real per-channel cells without changing this structure.

**Scope header — removed (#7149, owner review 2026-10-07).** The eyebrow `Notifications.Personal.Title`
(«Ваші сповіщення», #3867) is gone: the body now opens straight on its first block. It existed to name the scope
change beneath `TenantNotificationDefaultsBody` on the Space page; there the block's own eyebrows («Підключення…»,
the topic groups) already carry the scope, and on the Account page it headed a list that needed no heading.

Order, top to bottom:

0. **Quiet hours, then Digest** (Account scope) — the first two blocks (#7149; see *Quiet hours* and *Digest*).
   **Multi-studio (#5826 → #7117).** The `MultiStudioNote` ("showing X, you are also a client of N more") is
   **deleted**: the «Підключення до сповіщень про події навчальних просторів» block below carries one row per space the person is a
   client of. Type-row *preferences* still resolve against `studios[0]` (the "one studio for now" limitation of
   `OnInitializedAsync`) — the channel rows are what now cover every space.
1. **Delivery rows** (render first — *where*, above *which*, #2570). **Since #7117 these two rows are no longer
   separate rows: see *Role-scoped sections* below — they are the Telegram / Facebook-Instagram items of the channel
   block's «⋯» menu. The per-state copy below still governs what that menu says.**
   - **Telegram** `AssistRow` — Connected → Disconnect (with a confirm step); connectable → a Connect
     deep-link; no working bot → an honest "unavailable" detail, no action. **The connectable detail text
     (#3867) names what Connect actually does**: it opens a chat with the studio's own Telegram bot — the
     same bot the studio's clients use to book — and starting that chat is what turns delivery on. There is
     no separate FlowOS-branded bot; architecturally there cannot be one under the current one-bot-per-tenant
     design (`TelegramConnectClient.cs`, `NotificationsSettingsBody.razor` #2671 comment). Stating this
     inline is what makes the deep link legible instead of surprising the reader once the chat opens.
     **A second path into the connectable state, "I already messaged the bot" (#4514).** A bare `/start`
     against the studio's bot — sent from Telegram directly, with no deep link — already creates a
     reachable-but-unnamed *Pending* binding, and until now the only way to name it was the Connect
     deep-link above (which mints a *fresh* chat) or the full web handoff. The connectable state now also
     shows a secondary, low-emphasis text action, **"Already messaged the bot? Enter the code"**
     (`Notifications.Telegram.EnterCode`), that reveals a single text input + **Confirm** button. The code
     is the one the bot's `/start` reply carries; entering it calls `ITelegramConnectClient.AdoptAsync`,
     which resolves the exact Pending binding the code names and activates it for the signed-in actor —
     never "the one Pending binding that happens to exist," because two people pressing Start on the same
     bot in the same window must not let one claim the other's chat. An unknown, expired, already-used, or
     cross-tenant code refuses via the same `_message` line `DisconnectAsync` already uses
     (`DomainAction.TryAsync` net), and a **short, human-typable** alphabet (unambiguous, no 0/O/1/I/L)
     rather than the long link-code's base64url — this one is read off a phone screen and typed, not
     tapped. Order of preference stays Connect deep-link first (a single tap), this code second, the full
     web handoff last.
     **The reveal renders below the row, not inside `AssistRow`'s `Trailing` slot (#5171).** It shipped
     in `Trailing` alongside the Connect link — two controls in a slot `AssistRow`'s own canon (§6a)
     reserves for one, and `.asr-trailing`'s `flex: 0 0 auto` does not shrink to fit them, so the slot
     outgrew the row and printed the "Enter code" text and, once revealed, the input and Confirm button
     over the title. It now sits in its own `.ns-telegram-code` block immediately under the Telegram row,
     the same shape Quiet hours already uses for a control that only appears sometimes (its `.ns-qh-window`
     beneath its own `AssistRow`) — leaving `Trailing` with exactly the Connect link.
   - **Facebook/Instagram** `AssistRow` — **superseded by #7121 for the person-level path (see *Person-level
     Messenger block*); the text below is the studio-Page flow, kept because it is hidden, not deleted.**
     **#3858 correction, restores the three honest states #3854
     temporarily collapsed to two.** #3708 shipped a "connectable" state that navigated to a plain Meta
     OAuth login (`/connect/messenger/{surface}/start`) and stored the login's `GET /me` id as the
     binding's Send-API `PageScopedUserId`. #3854 confirmed against Meta's own Messenger Platform docs
     that this id is never a real PSID: a PSID/IGSID only exists once the person has messaged the
     studio's Page/IG account first. #3858 ships the corrected mechanism
     (`docs/architecture/messenger-identity-binding.md`): a **link code**, mirroring Telegram's, carried
     by an `m.me`/`ig.me` deep link's `ref` parameter and redeemed by the inbound webhook — not an OAuth
     redirect. The row is three-state again, same shape as Telegram's:
     - **connected** → binding's `DisplayName` (or a generic label if none was returned) + a
       **Відключити** action (inline confirm, same shape as Telegram's).
     - **connectable** → a studio has a connected Page/IG account, and this person has no binding on it
       yet → a **Підключити Facebook/Instagram** deep link (`m.me/<page-id>?ref=<code>` for Facebook,
       `ig.me/m/<username>?ref=<code>` for Instagram — `MessengerPageConnection.Username` captured at
       connect time, resolving messenger-identity-binding.md's open question #2), same `<a>`-styled
       action as Telegram's Connect link. Opening it and messaging the account is what completes the
       connection — there is no in-app confirmation step, since FlowOS only learns of it via the inbound
       webhook. A studio connected on Instagram whose connection predates the `Username` field (still
       null) falls through to **unavailable** rather than minting a link `ig.me` cannot resolve.
     - **unavailable** → no studio Page/IG account connected for either surface — same detail text as
       "no Meta Page connected for this studio," since there is currently nothing to connect *to*.
     - Only **one** row for both surfaces, matching the issue's single «Підключити Facebook/Instagram»
       action (AC1): the client resolves whichever surface (Facebook, then Instagram) the studio has a
       connected Page for and mints the link code / deep link for that one — there is no per-surface
       picker in this pass. A studio with both connected is a two-Page/two-binding case with no design
       yet; deferred, not silently guessed at.
   - **Removed (#5603).** A static, unactionable `AssistRow` naming the sign-in address used to render here.
     It duplicated the editable "Email address" row `SecuritySettingsBody` already shows on the same settings
     ring's Безпека tab (FlowOS#5015) — a person reading top-to-bottom saw the identical address twice, once
     as an inert fact and once as an editable field, with no reason for the pair. "Where mail goes" stays
     answered by the `booking.confirmed` row's own composed channel label ("Email" / "Email · Telegram")
     below, which is the row that actually depends on the address being reachable — a bare delivery-row
     duplicate of an editable field elsewhere is not information this body needs to restate.
2. **Preference sections**, one per taxonomy `NotificationCategory` that has ≥1 delivered type for this
   person, in order **Transactional → Operational → Marketing**. Each section is a small eyebrow header
   (`.ns-cat`) followed by its type rows (`AssistRow`, `Icon="bell"`, title + channel-label detail):
   - **Transactional** rows render **no toggle** in the trailing slot (never editable off — blueprint line
     46; taxonomy `IsOptOutable == false`). *booking.confirmed* is the one always-on receipt today (#2860
     split ruling), and it is also the section's only row. #5603 removed the per-row "Завжди" badge because
     the category header already stated the same fact ("Транзакційні · завжди увімкнено" — "Transactional ·
     always on"), reasoning the header alone was enough. #5730 (owner ruling, chat 2026-09-17: «Лучше
     убрать») removed the header's own "· always on" suffix as well — the #5603 spec's rationale for
     keeping it (a reader might not know why the section has no toggle) did not survive the owner's own
     read of the surface. The header now reads plainly **"Транзакційні" / "Transactional"**, matching the
     Operational/Marketing headers' shape; nothing on this surface states the always-on fact today. If a
     second Transactional type is ever added, revisit whether either marker earns its place back.
   - **`booking.confirmed` is the first type delivered on more than one channel (#3671).** A studio
     without a working Telegram bot previously left the client with zero delivered channels for their own
     booking receipt. Email now has no binding precondition, so it is requested unconditionally alongside
     Telegram; the row's channel label reads **"Email"**, and **"Email · Telegram"** once the person's
     Telegram is connected. This is the composed-label form the *Layout* note above reserves for a type on
     >1 channel — full per-channel cells remain deferred until a second such type exists; one label
     concatenating both channel names is the honest minimum for exactly one type on exactly two channels.
   - **Operational / Marketing** rows show a `FlowCheckbox` toggle that persists via the existing
     preference command (opt-out for Operational; opt-in for Marketing). *collaboration.invited* and
     *telegram.waitlist.promoted* are Operational (opt-out-able).
   - **`booking.host_notified` (#3645) is the second type on >1 channel**, following the same composed-label
     form `booking.confirmed` established (#3671): Email unconditional, "· Telegram" appended once
     connected. Person-addressed (`actor:<guid>`, platform-scoped preference, same reasoning as
     *collaboration.invited* — the studio side of a booking reaches the instructor or the tenant's Host
     account regardless of which studio they're currently viewing). Shown to a person who holds the **Host**
     or **Teacher** facet — the two facets the resolved recipient can actually be (assigned, linked
     instructor or Host-role fallback); a Student-only person never receives this type and gets no row for
     it.
   - **`booking.host_cancelled` and `booking.host_seat_released` (#3871) complete that row's picture** —
     same gate, same facets, same platform scope and same composed-label form as `booking.host_notified`.
     **Two rows, not one**, because they are two preferences over two template keys and they ask different
     things of a host: someone **left** a class (a seat that may be worth refilling) versus an **unpaid
     hold that lapsed** on its own. A host may reasonably mute the second and keep the first.
     **#3874 fix — the toggle mutes every channel the row names, not only the primary one.**
     `OnToggleAsync` now persists a preference for `type.Channel` (the primary) and, when the label is
     actually showing it (i.e. `SecondaryChannel` is connected), for `SecondaryChannel` too — same
     `isEnabled` value on both, both aggregates already carrying a per-channel `Channel` field so no domain
     change was needed. Switching a row off with Telegram connected now stops both the e-mail and the
     Telegram message; with Telegram not connected (the label reads "Email" alone), only Email is written —
     writing a preference for a channel the label never mentions would be a silent, undiscoverable side
     effect. The read side was conflated the same way and is fixed alongside it: both the platform- and
     tenant-preference loads used to key `_enabled` by notification type alone, so whichever channel's row
     loaded **last** decided what the checkbox showed; they now match the row's **primary** channel
     specifically. This applies to all four multi-channel types today — `booking.confirmed` (#3671),
     `booking.host_notified` (#3645), `booking.host_cancelled` and `booking.host_seat_released` (#3871).
     **Deferred, not shipped here:** real per-channel toggle cells (independent Email/Telegram switches on
     one row) — a bigger UI change than this bug warranted; a single switch governing every channel the row
     names is the fix, per the issue's own accepted alternative.
     The split is forced as well as useful: `RequestNotificationCommand` carries no parameters, so a
     template is static per (key, locale) and the only way to say *which* thing happened is to choose a
     different key. The lapse row exists rather than being suppressed as noise because `BookingCreated` is
     raised at **reservation**, before payment — so `booking.host_notified` already announced every hold,
     including the ones never paid for. Without the lapse message those bookings vanish in silence and the
     host's picture of their own class is wrong, not merely incomplete.
   - **`payment.host_received` (#3872) closes the studio's picture with the money leg**, and is the last
     row of epic #3647. Same gate, same facets, same platform scope and same composed-label form as the
     three booking host rows above. **One row, not four**, though the product raises four distinct
     settlement events (`PaymentCompleted`, `MonobankPaymentCompleted`, `PosChargeCompleted` for the
     in-person terminal, and `PaymentAccepted` for cash recorded by hand): the host is choosing whether to
     hear that money arrived, not by which rail it arrived on. A per-rail switch would let a studio mute
     cash while still being told about cards — a **partial** picture that reads as a complete one, which is
     the precise failure the fan-out on the handler side exists to prevent.
     Two settlements deliberately produce **no** row-triggering message, because each would state something
     false: a *Comp* or *WriteOff* (nothing changed hands, and it echoes the host's own action back at
     them), and a settlement against an already-**voided** order (that money is owed straight back, per
     #3699/#3821 — announcing it as income says the opposite of what happened).
     **The message names neither the payer nor what they paid for, and that is a contract limit rather than
     a wording choice.** `RequestNotificationCommand` carries no data payload and template resolution is a
     static (key, locale) lookup on every channel — measured across the product, **zero** templates carry a
     placeholder. So this row's message matches its three siblings: it states the fact and points into
     FlowOS for the detail. Parameterised templates are filed separately so they land for all four host
     legs at once rather than making one row inconsistent with the rest.
   - **`attendance.occurrence_needs_closing` / `_escalation` (#5724) close a gap epic #5591 opened**: the
     taxonomy classified both Operational (opt-out-able) when #5624 shipped `UnclosedOccurrenceReminderSweeper`,
     but no row ever offered the switch, so the person's only lever was the studio's category default. Same
     gate, same platform scope and same Email-only channel as the three booking-host rows above (the sweeper
     always addresses the resolved teacher, and on escalation the host, by actor — never a CRM client). Two
     rows for two template keys and two moments — the 2h teacher-only nudge and the 24h escalation that also
     reaches the host — same "two preferences, two things asked" shape as the cancellation pair.
   - **`booking.reminder.upcoming` (#5724, #5623) is the participant side of the same epic-#5591 gap**: a
     class the reader is booked on starts soon (24h and 2h before). It renders in the client-audience group
     (`studios.Count > 0`, alongside `booking.confirmed`) but is **platform-scoped** like the host rows
     above — `ParticipantReminderSweeper` addresses it `RecipientRef.ForActor`, because the CRM client row
     this body resolves is, by construction, linked to the signed-in actor. Primary channel Email (always
     reachable, never gates the toggle) with Telegram composed in once connected, matching every other
     multi-channel row's convention — the sweeper itself prefers Telegram first at send time, but that
     ordering is a delivery choice the preference does not need to mirror; muting both channels (the
     existing #3874 dual-write) suppresses the reminder on either path.
   - **`payment.client_checkout_abandoned` / `_final` (#5724, #5625) is the third #5591 gap**: an online
     checkout was started and never completed. `PaymentReminderSweeper` addresses the same booking's payer
     the way `booking.confirmed` already does (the CRM client this body resolves), Email only — no Telegram
     leg exists for this type. Two rows for two template keys: the 1h nudge and the 12h-before-class final
     notice are independent preferences a person may reasonably want split.

## Second level — «Окремі сповіщення» (#7460 layer 2, boards `NotifSettingsMore`, `NotifTypes`)

Account scope only (the Teacher and Space bodies keep their lists). The first screen carries no fine tuning (D24-N3, DEC-267 item 4): the device and channel rows, «Що нового», the team chat for a space member, «Тихі години», and one row at the end under «Ще» — «Окремі сповіщення · підсумок дня · вимкнути тип ›». It opens the second level inside the same body (`_typesOpen`, «‹ Сповіщення» on top; on 1440 the same content is the sub-step of the settings panel, D52-D1): a one-line rule (the urgency is FlowOS's, here a type can only be switched off — DEC-265, D22-R2), «Дайджест» (the daily digest switch moved here), then the types by topic, **one switch per type** — it switches the type off or on across its connected channels (disabled when no channel of the type is connected); a mandatory type says «обовʼязкове» and has no switch (DEC-267 item 3). The per-channel «⋯» menu stays for the Teacher and Space scopes. The «nothing to configure» note shows on the second level only.

**The push rows by relation** (D52-X27, #11364, boards `NotifTypes` / `NotifTypesScrolled`): «Я вчуся · Я веду · Мій простір · Розмови», a group shown to a person who has that relation. «Оплата» of «Я вчуся» reads
«нагадування, незавершена оплата, подарунки» and is seen by **everyone who has paid** (D52-X39e, #11551): a payer who learns nowhere sees «Я вчуся» with that row alone. «Has paid» is the read of «Мої оплати»
(`PushRelations.HasPaid`: a settled payment of the person's, whatever became of it). The gift notice itself is «Інфо», in the app only, so the row's switch has no key of its own for it.
Every row of this level is drawn by `NotifTypes` (#11551): `AssistRow` variant `Types` — no icon disc, no side inset (headers, title and rule share the rows' left edge), a detail that wraps. The Teacher and Space
bodies keep the `Settings` variant.

## Rebuilt layout — facet filter, topic groups, channel indicators, row menu (#7055, epic #6941)

Governed by page-canon §5b (rules 2–4: no help caption under a self-evident control, the control stays on the
row, one inline commit per row, no page-level «Зберегти»). **The preference model is unchanged** — no new
aggregate, no new command; every write goes through the existing per-channel
`SetPreference`/`SetPlatformPreference`, which already key on `(type, channel)`.

- **Facet filter — removed (#7117).** The `FlowSegmented` and its view-state are gone; see *Role-scoped sections*.
- **Grouping by topic**, replacing the Transactional/Operational/Marketing eyebrows: **Бронювання**
  (booking.confirmed, reminder, waitlist, host booked/cancelled/seat-released), **Оплата** (client checkout
  ×2, host received), **Заняття** (occurrence needs closing ×2), **Співпраця** (collaboration.invited). The
  taxonomy category is not shown any more; it still decides whether a row is editable (a Transactional row
  has no menu — never opt-out-able, same as before).
- **Channel indicators** on each row (the row's detail line): every channel the type is *deliverable on* is
  named with a state — **active** (filled dot, normal text), **available but off** (hollow dot), **not
  connected** (dimmed, struck through, with «· не під’єднано»). State is a dot **plus** text, never colour alone.
- **Action menu.** A trailing «⋯» (44px hit area) opens an inline strip **under the row** (the quiet-hours
  `.ns-qh-window` shape — no popover primitive, no dialog on phone): one item per deliverable channel
  (writes that channel's preference only; a not-connected channel's item is disabled) and **Вимкнути все** /
  **Увімкнути все**. Each item commits on click and shows the row busy while in flight; one menu open at a time.
- **Telegram as the studio's bot (DEC-101/ADR-0005 note).** In the UI the Telegram channel reads as «бот вашої
  студії». The mechanism is **not** a per-studio bot: delivery runs through the platform bot, and the
  person-owned `PlatformTelegramBinding` is what DEC-101 ratified. This is presentation only; the #5319/#5825
  platform-verified copy above is unchanged and no domain type moves.
- Quiet hours and Digest are untouched (Account scope only).

## Role-scoped sections, spaces block, brand-icon channels (#7117, epic #6941)

**Role filtering is a consequence of the roles held, not a control.** `NotificationsSettingsBody` takes a
`Scope` (`NotificationsScope`: `Account` · `Teacher` · `Space`) and the category it lives under decides what it
lists. Roles are read by **membership**, not the active facet (#2762) — the effect is the person's whichever hat
is worn.

| Category (settings tree) | Scope | Lists |
|---|---|---|
| Акаунт → Сповіщення | `Account` | the learner's notifications (`booking.confirmed`, waitlist, reminder, checkout ×2) when the reader is a client of ≥1 space; **Quiet hours** and **Digest** first (person-wide, stay here — owner ruling 2026-10-07; first on the page since #7149); the «Підключення до сповіщень про події навчальних просторів» block |
| Викладач → Сповіщення (`teacher-notifications`) | `Teacher` | `collaboration.invited`; teacher-flavoured host-side types (`booking.host_*` ×3, `attendance.occurrence_needs_closing`); the host-flavoured ones too when the reader teaches but does not host; one channel row for their own practice |
| Простір → Сповіщення студії (`space-notification-defaults`) | `Space` | below `TenantNotificationDefaultsBody`: host-flavoured types (`payment.host_received`, `attendance.occurrence_needs_closing_escalation`); the teacher-flavoured ones too when the reader hosts but does not teach; one channel row |

Every type is listed **once**, in the role it is mostly about. A student-only person sees only learner rows; a
teacher role adds the «Викладач» category; a host role adds the rows to the space category. No segment filter,
no «Усі · Учень · Викладач · Господар».

**Block «Підключення до сповіщень про події навчальних просторів»** (renamed from «Сповіщення від просторів для навчання», #7149) replaces `Notifications.MultiStudioNote` and the two delivery
rows. Same shape as every other block: an eyebrow, then one `AssistRow` per space the person is a client of —
**all** of them, not the first — title = the space name, the detail line = channel indicators, trailing = the
same «⋯» (44px) that opens the inline strip under the row. The menu carries the honest-state line for the
channel, then the actions: Telegram connect (deep link) · «Already messaged the bot? Enter the code»
(reveals below, never in `Trailing`, #5171) · Disconnect (inline confirm). **Facebook/Instagram are no longer in
this menu (#7121):** a Messenger binding is the person's own, not a space's, so it has its own block above —
see *Person-level Messenger block*. Teacher / Space scopes show **one** row for the reader's own practice,
Telegram only.

- **One Telegram connection per space, not per person.** Telegram's binding the dispatcher resolves is
  tenant-scoped, so each space row connects *its own* bot. Messenger is the opposite and is **not** in these rows
  any more (#7121 / DEC-167): its binding is the person's, made on the FlowOS-operated platform Page, so repeating
  it in every space row would ask the person to choose a studio for something that has none.
- **The studio-Page flow (#3858) is hidden from this body, not deleted.** `IMessengerConnectClient` and its
  handlers stay registered; where a person has both bindings the platform one wins (the worker prefers it).
  The «two Pages» case that was deferred here disappears with it.
- **Brand icons on the surface.** Each channel is named with its glyph from the existing monochrome set in
  `FlowIcon` (`telegram`, `facebook`, `instagram`, `mail`) — simplified silhouettes drawn on the icon grid and
  `currentColor`, **not** the official trademarked marks, so no logo licence applies (the icon comment in
  `FlowIcon.razor` forbids swapping in the official assets). Status is **dot + text + glyph**, never colour:
  active (filled dot) on type rows. In the spaces block the indicator is icon + label only (#7149) — no dot, no state suffix, and a channel that is not connected is not drawn. Type rows show the same indicators per deliverable channel.

## Spaces block rework — logos, icon-only indicator, menu hint (#7149, epic #6941)

Owner review 2026-10-07. Governed by page-canon §5b (rule 2: no help caption under a self-evident control).

- **Studio mark in the row.** The leading icon of a space row is the space's logo (`Tenant.LogoRef`, an opaque
  media key served at `/media/{ref}`) when it has one, the `bell` icon otherwise. Teacher / Space scopes (one row for
  the reader's own practice, no name) keep the bell.
- **Indicator is icon + label only.** The `ConnectionSuffix` text («· вимкнено» / «· не під’єднано») is deleted. A
  channel appears in the indicator **only when it is connected**: a not-connected Telegram is simply not drawn, and
  its state is told in the «⋯» menu (below). A row with no connected channel shows an empty indicator and the menu.
  Channel icons are **right-aligned in the detail line, email rightmost** (Telegram, then Facebook/Instagram when a
  type row has them, then email last). On the type rows the indicator is likewise icon + label + dot only (#7149 follow-up, owner): **no status text («· не під’єднано», «· вимкнено») and no strike-through** — a not-connected channel is a hollow, dimmed dot. The state is told in the «⋯» menu, whose item for a channel reads «Увімкнено» / «Вимкнено» / «Не під’єднано».
- **Menu explanation.** The strip opens with the honest-state line; when Telegram is **not connected** it is a
  short sentence saying what Connect does (`TelegramDetail`, already per-state). «Увімкнути все» /
  «Вимкнути все» on a **type row** is enabled only when enabling is possible — i.e. at least one deliverable
  channel is connected; otherwise it is `disabled`.
- **Order of the page (Account).** Quiet hours → Digest → Messengers → spaces block → type-row topic groups.

## Quiet hours (#2861, #7149)

A **Quiet hours** block (its own `.ns-cat` eyebrow) lets a person pause non-urgent notifications during a nightly
window. **It is the first block of the Account page, followed by Digest (#7149)** — person-wide settings come before
the per-space and per-type ones.

- An **enable** toggle (inline-save). Its hint is the single phrase **«Тільки термінові сповіщення»** /
  "Urgent notifications only" (`Notifications.QuietHours.Hint`, #7149 — was a three-sentence explanation).
  When on, two [`FlowTimeField`](../FlowTimeField/spec.md)s (**From** / **To**) reveal, each saving on change,
  plus a muted line naming the zone the times are shown in. `MinuteStep="5"`.
  - **These were native `<input type="time">` until #3421, and the swap is a correctness fix, not a
    restyle.** A native time input takes its 12h/24h presentation from the **browser's UI locale**, which
    the application cannot set — verified live in #3301 against `uk-UA`, `uk`, `en-GB` and `de`, none of
    which changed it. So this row rendered «10:00 PM» in a product that is 24-hour everywhere else, and a
    window misread by twelve hours shows up only as notifications arriving at the wrong time, days later.
    `FlowTimeField` is a sheet picker (hour grid → minute grid, #6827) whose cell **text is ours**, which is what guarantees 24h.
  - The control's own chrome lives inside the component; the studio-wide twin, `TenantNotificationDefaultsBody`,
    carries the identical control.
- **The times are shown in the viewer's own time zone (#7149).** The window is **stored** as wall-clock times plus
  an IANA `TimeZoneId`, and the dispatcher keeps reading it **in the stored zone** — storage and dispatch are
  unchanged. The body converts at the edge: it shows the stored window converted into the browser's zone
  (`Intl…timeZone`, captured via JS after first render; `QuietHoursClock.ToViewer`) and converts an edit back into the
  stored zone before saving (`QuietHoursClock.ToStored`), so a window means the same instant to the person and to
  the dispatcher whichever zone the device is in. The line under the fields names the **viewer's** zone, not the
  stored one (which printed «UTC» for anyone whose first save happened without a resolved zone). A never-set person
  defaults to *off*, 22:00–07:00, in their browser zone; until the browser zone is known the stored times are
  shown as they are.
- Effect: a **Normal/Low** notification requested inside the window is created immediately (the in-app
  list is unaffected — timing only) but its **channel dispatch** is held until the window ends; **Critical**
  bypasses. Deferral is by taxonomy **Priority** (#2859), not category.

**Scope limitation (documented follow-up):** deferral is applied at request time for **actor-addressed**
notifications (the person is named directly). A **client-addressed** notification (the studio's Telegram
booking/waitlist path, `client:<guid>`) resolves to the person only through CRM, which the Notifications
module must not reference — so those are not yet deferred (they deliver, never suppressed). Resolving them
belongs in the Web composition layer and is a follow-up.

## Digest (#2862, #7149)

Right after quiet hours — the second block of the Account page (#7149) — a **«Підсумок»** section (board `NotifTypes`, #11616) with a single
inline-save toggle (**«Підсумок дня»**, off/daily; detail «email · лише нетермінове»). When on, a person's *digest-eligible* notifications are held to a
daily boundary and **batched into one email** instead of arriving individually.

## Person-level Messenger block (#7121, DEC-167)

**Who & where.** Any person who has a Facebook or Instagram account, on a phone first. Lives **only** in
*Акаунт → Сповіщення* (`Scope = Account`), as the block under Quiet hours and Digest and above «Сповіщення від
просторів для навчання». It is person-wide, like Quiet hours and Digest, so Teacher and Space scopes do not
carry it. **Primary action:** «Підключити». There is no page-level primary action — settings rows are
self-contained (page-canon §5a).

**Shape.** An eyebrow **«Месенджери»**, then **two independent `AssistRow`s** — Facebook and Instagram — each
with its own glyph (`FlowIcon facebook` / `instagram`, the existing monochrome set), its own state, and its own
«⋯» (44px) that opens the same inline strip under the row as every other channel row. No studio is named or
chosen anywhere in the block.

**State is dot + text + glyph, never colour alone**, and the text is the owner's list:

| State | Indicator | The «⋯» strip carries |
|---|---|---|
| не підключено | ○ hollow dot, «не підключено» | note · **Підключити** |
| очікуємо повідомлення | ◐ half-filled dot, «очікуємо повідомлення» | note · **Відкрити Facebook** (the deep link, `target=_blank`) · **Оновити** · **Скасувати** |
| підключено | ● filled dot, «підключено · {name}» | note · **Відключити** (inline confirm, same shape as Telegram's) |
| відкликано | ○ hollow dot, «відкликано» | note · **Підключити знову** |
| помилка | ● rose dot, «помилка» | note naming the cause · **Підключити знову** |

«Помилка» is a `Failed` binding — a terminal send failure on the person's account (they blocked the Page, or the
account is gone). It clears by itself when the person writes to the Page again, or by connecting again.

**Interaction.** «Підключити» mints a code **on that tap, never on a read** (a mint revokes the previous pending
one, so minting per view would kill the link the person just opened) and the row moves to «очікуємо
повідомлення»; the strip then offers the deep link as a normal anchor. Two taps, deliberately: opening the link
from the click handler is blocked by browsers' popup rules, and navigating away would drop the page. Completing
the connection happens in Messenger, not here — FlowOS learns of it from the inbound webhook, so there is no
in-app confirmation step. **The row does not poll** (owner, 2026-10-07): the strip's **Оновити** re-reads the
state, and so does reopening the page. Disconnect is FlowOS-side only; Meta has no call to unsubscribe a person.
**Because the row does not poll, it says so (#7216).** The «очікуємо повідомлення» note names the refresh as the
next step: «…Ця сторінка сама не оновлюється: після надсилання поверніться й натисніть «Оновити»…» — the button label
is passed in, not repeated, so the two cannot drift. The earlier note ended «після цього підключення завершиться»,
true on the server and false on an open page: on prod (2026-10-08) the binding was active while the open page kept
saying «очікуємо», and the owner connected again several times believing it had failed.

**When the platform Page is not configured the whole block is hidden** (owner, 2026-10-07) — not shown as
«помилка» to everyone. A surface counts as configured only when the operator has set every part it needs
(`Messenger:Platform:*`); Facebook and Instagram are checked separately, so a block can show one row.

**What this does NOT add:** a studio picker, a single combined «Facebook/Instagram» control, polling, a
manual refresh button on the row itself, or any new page.

Copy: `Notifications.PlatformMessenger.*` in `SharedResource` (en + uk).

Removed with this change: the facet filter and its state (`_facets`, `_facetIndex`, `NsFacet`, `ForFacet`),
`Notifications.Facet.*`, `Notifications.MultiStudioNote`, the standalone Telegram and Facebook/Instagram rows,
and the no-studio delivery copy that described them (a person with no space relationship has no channel block).

## Connected-channel gating (#2860 AC)

A preference cell is a **live** toggle only when its delivery channel is actually reachable for this
person. A Telegram-delivered row whose Telegram is **not connected** renders its toggle **disabled** with a
"connect Telegram first" hint (`.ns-gate-hint`) — the setting is not lost, it simply cannot take effect
until the channel exists, and the Connect action is the delivery row directly above. Email is always
reachable (the person's own address), so Email rows never gate. A **Transactional** row on an unconnected
channel still shows always-on, plus the same connect hint (it *will* arrive once connected) — **unless the
row's primary channel is already reachable regardless of Telegram**, which is exactly `booking.confirmed`
since #3671: its gate is keyed on Email (always connected), so the hint never renders for it, and the
top Telegram delivery row's own "studio has no working bot" detail is no longer a verdict on whether this
receipt arrives — it still will, by email.

**The request side now agrees with this page (#3893).** This gating was, until then, the only place that
asked whether a channel could reach the person: the three host-addressed handlers requested Telegram (and,
since #3680, Messenger) unconditionally, so a host whose settings correctly showed a *disabled* toggle
still got a delivery row on that channel — one that could only fail. Measured on staging over every
host-addressed notification ever written: Telegram failed **4 of 4** with `recipient_not_resolved`, three
retries each; the control in the same query was InApp rows to the same actor reading `Sent`. Requests are
now filtered through the same reachability question the dispatcher asks (`HostChannelReachability` over
`NotificationRecipientReach`, shared with both dispatch workers so the two cannot drift).

Two consequences worth stating, because they are what makes this safe rather than merely tidier. **Email is
never filtered**, so a host who has connected nothing still receives every host notification — the gate can
never decide that somebody hears nothing. And **an unreachable channel is not a muted one**: this asks only
whether an address exists, while the preference above asks whether the person wants it. A preference is a
decision they can reverse; an absent binding means there was never anywhere to write to.

## States

- **Loading** — `aria-busy` muted line.
- **Telegram**: connected · connectable · unavailable (three honest details, never one hopeful one).
- **Facebook/Instagram (#3858)**: connected · connectable · unavailable — three states, same shape as
  Telegram, since the link-code design shipped.
- **No studio relationship at all (#3868)** — a FOURTH state, ahead of the three above: a person who is
  nobody's CRM client and holds no staff tenant has no tenant to resolve Telegram/Messenger delivery
  against at all. The unavailable text ("this studio has not set up …") has no referent for them — it
  is not that a studio hasn't configured the channel, it's that there is no studio. Both delivery rows
  show an unnamed, non-tenant-specific note instead (`Notifications.Telegram.NoStudio` /
  `Notifications.Messenger.NoStudio`) and neither tenant-scoped client is queried. The
  connected/connectable/unavailable states above are only reachable once a real tenant is resolved (a CRM
  client relationship, or, for staff, their tenant claim).
  **Telegram's own sub-state (#5319).** `NoStudio` is honest only when there is truly nothing to say about
  this person's Telegram — and since DEC-122 (channel order reversed by DEC-152) that stopped being universally true: the platform phone-door
  sign-in flow already asks most people to verify a `PlatformTelegramBinding` (DEC-101/ADR-0005, owned by
  the PERSON, not a studio) before they ever reach this page. `NoStudio` unconditionally claiming "there's
  no studio to send notifications to yet" was blind to that — a person whose Telegram identity is already
  verified at the platform level saw a row that talked past it. The Telegram row now asks
  `ITelegramConnectClient.HasActivePlatformBindingAsync` (platform-scoped, no tenant argument, mirroring
  `IPlatformTelegramBindingRepository.ListActiveByActorAsync`) — since #5825, unconditionally, not only
  when `_tenantId == Guid.Empty` — and shows `Notifications.Telegram.PlatformConnectedNoStudio` instead of
  `NoStudio` when it comes back true and no tenant is resolved. That
  text names the real state without overclaiming a delivery path this component does not build: the
  person's Telegram identity IS verified, but booking/waitlist notifications are still tenant-addressed
  (`client:<guid>`) and this platform binding is not what `TelegramNotificationDispatchWorker` resolves —
  so the text says the identity is known, not that studio notifications will now arrive. **Messenger has no
  platform-scoped equivalent to ask** (no `PlatformMessengerBinding` exists — a Facebook/Instagram binding
  is inherently a studio Page/IG connection, DEC-101 is Telegram-only), so `Notifications.Messenger.NoStudio`
  is unchanged and stays honest as-is.

  **Extended to a resolved tenant too (#5825).** The `_tenantId == Guid.Empty` gate on the platform-binding
  query made the answer depend on an unrelated fact — whether this person happens to be a CRM client of a
  studio yet — instead of the platform identity itself, which is equally true and equally cheap to ask
  either way. `_platformTelegramConnected` is now fetched unconditionally in `OnInitializedAsync`, and
  `TelegramDetail`'s tenant-resolved branches read it too: the *Connected* branch is unchanged (delivery
  already works, the platform fact adds nothing), but *connectable* (`DeepLink` present) and *unavailable*
  — both the client-framed and staff-framed copy, named or unnamed studio — each gained a
  `…PlatformVerified` sibling string that keeps the tenant-scoped state's own sentence and prefixes it with
  the same "Your Telegram is verified, but…" framing `PlatformConnectedNoStudio` established, rather than
  reading as if DEC-101's binding does not exist the moment a studio relationship happens to be resolved:
  `NotConnectedPlatformVerified` / `NotConnectedStaffPlatformVerified` /
  `UnavailablePlatformVerified` / `UnavailableNamedPlatformVerified` / `UnavailableStaffPlatformVerified`.
- **Naming the studio (#3868)** — when the *unavailable* state is reached with a real, CRM-resolved tenant
  (a client relationship), the detail names it (`Notifications.Telegram.UnavailableNamed` /
  `Notifications.Messenger.UnavailableNamed`, `"{0} has not set up a Telegram bot yet."`) rather than the
  unnamed "this studio…" text.
  **`_isStaffTenant` correction (#5730).** The unavailable branch used to render the client-framed
  "this studio…"/named-studio text for a pure-staff person too — #5603 branched Connected/Connectable on
  `_isStaffTenant` but left Unavailable unbranched, reasoning at the time that "this studio has not set up
  a bot" reads correctly regardless of audience. Verified live against a pure-staff demo account
  (`s6.teacher@demo.flowos.ua`, no CRM client relationship) that it does not: it names *a* studio in the
  third person on a page about the reader's own event notifications, the exact "copy mentions a studio on a
  practitioner surface" defect #5603's own DoD asked to eliminate. `_isStaffTenant` now routes Unavailable
  to `Notifications.Telegram.UnavailableStaff` ("No Telegram bot is set up yet — notifications about your
  own events can't be sent there") ahead of the named/unnamed client branches, which is unreachable for a
  pure-staff person anyway (`_studioName` is only ever populated via the CRM-client path).
- **Staff vs client framing (#5603).** `_tenantId != Guid.Empty` used to mean one thing to the Telegram/
  Messenger copy regardless of *how* it got resolved — a CRM client relationship (`studios[0]`) and a bare
  staff tenant claim (teacher/host with no client relationship of their own) read the identical, client-
  framed sentences ("сповіщення про бронювання та чергу приходять сюди" — a studio's booking/waitlist
  language). That is wrong for a practitioner reading about *their own* event notifications, not a studio's
  client-facing ones. The component now tracks `_isStaffTenant` (`_tenantId != Guid.Empty && studios.Count
  == 0` — a resolved tenant with no CRM client hit) and branches the Telegram connected/connectable copy on
  it: `Notifications.Telegram.ConnectedStaff` / `NotConnectedStaff` name the reader's own events (bookings,
  cancellations, payments) instead of a studio's clients. The unavailable/no-studio branches needed no such
  split — they already name the studio or its absence without claiming who the notifications are *for*, so
  they read correctly either way (this is about *who* the notification is for, not the separate
  `…PlatformVerified` split #5825 added later on top of the same branches, which is about whether the
  platform identity is also mentioned).

  **`NotConnectedStaff` correction (#5730).** #5603 shipped `Notifications.Telegram.NotConnectedStaff`
  still reading "Connect opens **your studio's** Telegram bot — the same one **clients** use for
  bookings…" — the connectable-state sentence was staff-framed in *tense* (talks about "your own events")
  but not in *content*, and directly contradicted #5603's own DoD ("copy no longer mentions a studio on a
  practitioner … surface"). The prior component test only asserted the client-framed sentence was gone, so
  it passed with the studio/client wording still present. Reworded to "Connect opens the bot that will
  notify you about your own events (bookings, cancellations, payments) once you start it" — no studio, no
  clients, matching `ConnectedStaff`'s own framing.

  The Facebook/Instagram row gates on the same signal: it renders whenever `!_isStaffTenant` — i.e. for a
  CRM client (`studios.Count > 0`) and, deliberately, for a person with no resolved tenant at all
  (`_tenantId == Guid.Empty`, the pre-existing #3868 "no studio" honest state — unrelated to this fix and
  left unchanged). Only a **pure-staff** person (`_isStaffTenant` true — a resolved tenant with no CRM
  client relationship of their own) sees no row at all. There is no host-addressed Messenger delivery path
  (`docs/architecture/messenger-identity-binding.md` — a Messenger binding is inherently a studio Page/IG
  connection), so that audience has nothing this row could ever offer them; showing it would only ever
  resolve to "unavailable," which is a state to not render rather than a state to explain.

  **The dual-hat person, decided (#5810).** #5603 left this deliberately unsolved: a teacher/host who is
  *also* someone's CRM client fell through `_isStaffTenant`'s exclusion (`studios.Count == 0`) straight into
  the client-framed copy, on **every** surface that renders this body, including `/practitioner/settings` —
  verified live on staging 2026-09-17 against `stand.host` (a demo host who is also a CRM client of their
  own demo studio): the Telegram row read "«Підключити» відкриває власного Telegram-бота студії…", the
  client-framed `NotConnected` sentence, on the one settings page that is unambiguously about their own
  practice. The framing question ("your own events" vs "the studio's clients") is answered by **facet
  MEMBERSHIP** — does this reader hold Teacher or Host at all — not by whether they *also* happen to hold no
  CRM client relationship. A new `_isPractitioner` flag (`_isStaffTenant ||
  FacetRoles.HoldsAsync(Teacher) || FacetRoles.HoldsAsync(Host)`) now drives the Telegram row's
  connected/connectable/unavailable copy in place of `_isStaffTenant`, for the same #2762 reason
  `collaboration.invited` below gates on membership rather than the active facet: the effect is the reader's
  own regardless of which studio resolved the tenant or which hat is currently worn.

  **`_isStaffTenant` itself is unchanged** and keeps its narrower meaning (a bare staff tenant claim with
  *zero* CRM client relationships) for the one thing that still needs exactly that distinction: the
  Messenger row's visibility. A dual-hat person **is** a CRM client, so Messenger — inherently a studio
  Page/IG connection with no host-addressed delivery path — still has something real to offer them, and
  must keep rendering; only a *pure*-staff person (no client relationship at all) sees no row. Widening
  Messenger's gate to `_isPractitioner` would have wrongly hidden the row for exactly the population this
  fix is about.

  **Not solved, still deliberately:** the *cross-tenant* dual-hat person — staff at Studio A, a CRM client
  only of Studio B. `_isPractitioner` answers "is this reader a practitioner anywhere," which is honest
  about *who* the copy addresses but says nothing about *which* tenant's binding they are being asked to
  create — this body still resolves exactly one tenant (the "one studio for now" limitation above), so
  connecting via a Studio-B-resolved row only ever delivers Studio B's client-addressed notifications,
  never Studio A's host-addressed ones, however the copy is framed. Closing that gap needs the
  multi-studio work the note above already tracks, not a copy change.
- **Per-row saving** — the row's checkbox is `Disabled` while its write is in flight.
- **Channel not connected** — Telegram rows' toggles disabled + hint; Transactional shows always-on + hint.
- **Save error** — a single inline `role="status"` message line (shared by the toggles and the disconnect).
- **Empty** — a person who is nobody's client and holds no Teacher facet has no delivered types: the
  delivery rows still render (the surface is not empty), and a single `.ns-note` states there is nothing to
  configure yet (#2658 — no blank-slate layout under content that disproves it).

## Behaviour

- Preferences are **per-notification-type**, grouped visually by category (#2860 decision — no new
  category-level aggregate). Toggling a row writes that one type's preference; a category is "off" when its
  member rows are.
- Preference scope follows **where the notification is addressed** (#2678): a person-addressed type
  (`collaboration.invited`, `actor:<guid>`) saves against the **person** (platform preference, no tenant); a
  studio-addressed type (`booking.confirmed`, `telegram.waitlist.promoted`, `client:<guid>`) saves against
  the **studio**.
- Default is **enabled** for Operational (opt-out model); Marketing defaults **off** (opt-in) — both derived
  from the taxonomy classification, not re-decided here.
- **Push subscription (#3841 prep → #7455 live).** Turning a row **on** asks the browser for push
  permission (`Notification.requestPermission()`), never on load and never for the always-on Transactional
  rows (they render no toggle, so this method is never reached for them); the browser will not re-prompt
  once granted or denied. **Since #7455, a granted permission now creates a real Web-Push subscription**
  (`flowosEnsurePushSubscription`): the service worker's `pushManager.subscribe` with the VAPID public key
  from `GET /api/push/key`, recorded by `POST /api/push/subscribe` → `SubscribePush` (#7454). Declining
  leaves delivery on every other channel exactly as configured. The channel is dark until the server has
  VAPID keys configured (`/api/push/key` → 204), and the end-to-end send is verified on staging, not here.
- **iOS home-screen hint (#7455, DEC-264 D22-P2).** On an iPhone/iPad that is not already running as a
  standalone PWA (decided client-side, `flowosNeedsIosHomeScreenHint`), a note at the top of the body reads
  «На iPhone спершу додайте FlowOS на головний екран» with a «Як?» expander of the Share → Add-to-Home-Screen
  steps — iOS 16.4+ delivers Web Push only to a home-screen PWA. Shown on no other platform.

- **Eligibility is by taxonomy**: only **Low-priority Operational** types are batchable (blueprint §Digest).
  Critical/Transactional and Normal always deliver individually. Enforced by `DigestPolicy.IsEligible`.
- **Delivery-only, never in-app**: the in-app centre still lists each item individually — digest batches the
  *email channel*, it does not group the record (AC #3).
- **Email-first (documented follow-up)**: the Email sender takes an arbitrary body, so a combined digest
  email composes naturally (`DigestDispatchWorker`). The Telegram sender accepts only a templateKey (no body
  path), so a Telegram digest needs a new sender method — deferred. The mechanism is otherwise channel-
  agnostic.
- **Dormant until Low-priority types exist**: today every registered type is Normal, so nothing is eligible
  yet — the digest activates when Low-priority notifications arrive (e.g. the first-run nudges, #2876). The
  cadence preference, eligibility, hold-to-boundary and batching worker are all built and unit-tested.

## Canon cross-references

- **§5a** page-canon — settings surface: inline-saving line-rows, tone separation, **no Save/Guide/Close
  dock**, no full-width buttons.
- **§4a** component-canon — `AssistRow` is the line-row primitive; do not invent a parallel row.
- **blueprint** `notifications-ux.md` §Communication Preferences (category × channel, transactional
  always-on, channel availability from connected accounts) and its category table (waitlist = Operational).

## Discrepancies / deferred

- **True 2-D grid** deferred until a type is deliverable on >1 channel — structurally ready (row → cells).
- **Tenant-level defaults** (a studio pre-setting categories/channels) is a separate feature (#2863); this
  body edits the person's own preferences only.
- **Quiet hours / digest cadence** rows are separate features (#2861/#2862) — not in this body yet.
- **Category-header eyebrow padding (#5603).** The first `.ns-cat` ("Ваші сповіщення") is rendered with the
  same `18px 16px 6px` padding as every other category eyebrow, even though it is the first thing in the
  list with nothing above it to separate from — the mockup has carried `padding-top:0` on this one instance
  since it was written, and the component never implemented the override. Fixed as a narrow, mockup-matching
  CSS change. **Not** the bigger idea the owner also raised — baking a category's label text into an actual
  divider line rather than a standalone eyebrow above the list. No canon (spec, mockup, or `component-canon.md`)
  describes a divider-with-embedded-text primitive anywhere in the product today, and the plain-eyebrow shape
  this component uses is reused identically across 6+ sibling settings bodies (`TenantNotificationDefaultsBody`,
  `PaymentsSettingsBody`, `StudioSettingsBody`, `TelegramSettingsBody`, `IntegrationsSettingsBody`,
  `MessengerSettingsBody`). Redesigning it here alone would fork a shared primitive rather than fix this
  component — that redesign belongs in its own `component-canon.md` proposal, scoped to the primitive across
  every implementation, not to this issue.
- **`booking.host_notified`/Messenger send-side drift.** `BookingHostNotifiedNotificationHandler` requests
  delivery on `[Email, Telegram, Messenger]`, but no `NotificationTypeOption` in this body ever carries
  `NotificationChannel.Messenger` as a `Channel` or `SecondaryChannel` — a practitioner has no switch for the
  Messenger leg of their own booking notification, on any framing. Noticed while auditing #5603's Facebook/
  Instagram gating; not fixed here — it is a send-side gap, not a rendering one, and belongs in its own bug.

## Row captions (#7162)

`Notifications.Digest.Hint` and the four `Notifications.TenantDefaults.*Hint` captions are deleted; the quiet-hours caption stays at its #7149 length (27 characters, inside the 40-character `Detail` budget of `AssistRow/spec.md`).

## Row titles wrap (#13448)

In the list of notification kinds a row title wraps to the next line and is never cut off: it is the whole meaning of the row (`.ns-kinds`; see AssistRow, *A title that does not fit*).
