# «Ведучі» (`/practitioner/instructors`) — page spec

> **#9444 layer 6b (owner ruling 04.11, team chat 22:32): «Ведучі» is the space's OWN PAGE, not a settings category.** The route renders ONE `FlowMasterDetail`: the list on the left («Запити від викладачів» · «Викладачі» · «Інструктори», the actions «+ Запросити викладача» / «+ Додати інструктора»), and the card of a request, a teacher, an instructor, an invited teacher or the invite search in the panel beside it from 768 px (boards `DeskLeaders`, `DeskLeadersInvite`, `DeskLeadersInvited`, `DeskLeadersRequest`), a sheet over the list below. The body is `InstructorsSettingsBody` (kept by name); each card is `LeaderDetailFrame` — the ✕ from 768 px, the keys as the foot of the panel (`FlowPanelActions`) or the sheet's dock: «Прибрати з простору» · «Зберегти» · «Запросити» / «Написати», «Відкликати», «Відхилити» · «Прийняти». The menu item «Усе про простір → Люди → Ведучі», `SettingsDeepLinks.LeadersRoute` and `?active=facilitators` (and the old `leaders`) all end here; `?invite=1` opens the invite search at once. This page REPLACED the roster of #3335: its hard delete (#4750) is the archive of the removal card (D23-L4), its end of a collaboration is the reason picker of that card (D23-L5), its requests block is «Запити від викладачів». **The studio's «Порука» (vouch, #5544) had its only surface on the old roster and is on no board of the new page — it is not drawn there until a board names it.** The sections below describe the roster that was replaced and are kept as history.

## The page of a leader — `/practitioner/instructors/{id}` (#13737, D52-K31, D52-K37; boards `LeaderCard`, `LeaderCardInstructor`, `DeskLeaderCard`)

Trace ID: TRC-UI-PRACTITIONER-INSTRUCTORS-001

A row of the list leads to the leader's address. Under 768 px the card is a sheet over the list, 96 px from the top (D52-E13), closed by a swipe, a tap on the list above it, Esc or the system back; from 768 px it is the panel beside the list, the open row is tinted (`aria-current`) and ✕ leads to the list. It replaces the read-only sheet: `LeaderSheet` is now only the form of an instructor (create, contacts).

| line | shows | opens |
|---|---|---|
| Розклад | classes of this week (Mon–Sun, the space's clock) and their days; an empty week says how many are ahead; «занять попереду немає» | the list of classes by month, a row → `/me/event/{id}` |
| Наступне | the next class, its hall, «записано N з M»; absent when there is none | `/me/event/{id}` |
| Проведено | classes CLOSED this month, the last one and how many came; «проведених занять ще немає» | the list of closed classes, this month and the two before |
| Напрями | the disciplines of the classes ahead | — |
| Профіль (teacher) | «сторінка викладача», only when `/p/{slug}` answers | `/p/{slug}` |
| Співпраця (teacher) | «з {дата}» of the live collaboration; the owner of the space has none | — |
| Контакти (instructor) | the name, «{телефон} · змінити» or «додати телефон» | the form |
| Показувати на сторінці (instructor) | the switch | — |

Keys: «Прибрати» (boards `LeaderRemove`) and «Написати» for a teacher, «Запросити» for an instructor; without a phone «Запросити» opens the form first. No screen filters the calendar by a leader, so both lists are sheets in the pattern of `MyStudentVisits`. A leader of another space, or an archived one, answers «У просторі немає такого ведучого»: the roster of the signed-in space is the authority (`LeaderCardClient`). A line is `FlowValueLine`: the chevron stands only when it opens something.

# Instructors roster (`/practitioner/instructors`) — page spec (replaced by the page above)

Board: `canvas/Leaders.html`, `canvas/LeaderSheet.html`, `canvas/LeaderRemove.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **D21 (DEC-254, owner 2026-10-13):** a leader without an account is an «інструктор» (a dashed circle); «Викладач» has an account. The list, the phone, the flag «Показувати на сторінці» and the archive are specified by D23 (DEC-258).

Trace ID: TRC-UI-PRACTITIONER-INSTRUCTORS-001

**Layout (#9075, owner 2026-10-29).** This page and `/practitioner/instructors/new` declare `@layout MainLayout`, outside the folder's `PractitionerGateLayout` — the discipline gate belongs to the teaching pages only. Hosting a place is not teaching (`docs/ui/pages/onboarding/host/spec.md`), so a space host with no discipline chosen opens the roster instead of being sent to `/settings?active=teach-disciplines`. `/practitioner/venues` and `/practitioner/venues/new` follow the same rule. Guard: `SpacePagesSkipDisciplineGateTests`.

## «Запити від викладачів» (#9444, boards `LeadersRequests`, `LeaderRequestSheet`, `DeskLeadersRequest`; owner 03.11)

A teacher's request for space (sent from «Знайти простір») arrives in «Ведучі» (`InstructorsSettingsBody`) as the section **«Запити від викладачів N»** ABOVE «Викладачі» — the one place where a space meets teachers. A row = avatar · name · «<напрями> · <місто> · хоче вести у вас» · the pill «Відповісти»; the row opens `LeaderRequestSheet`: name, «Викладач FlowOS · запит <дата>», «Напрями», «Місто», the text link «Профіль викладача ›» (`/p/{slug}`), and the sheet's foot: «Відхилити» · the main key «Прийняти» (no label, DEC-397). **«Написати» is not on this sheet** — it appears only after acceptance, on the card of the teacher in «Викладачі» (DEC-397). Only the space answers a request (DEC-129): `ILeaderInviteClient.GetRequestsAsync` / `AnswerRequestAsync`, the aggregate refuses the other side and the refusal is shown in the sheet. The old requests block of `/practitioner/instructors` (text buttons) is the legacy page's own and is not touched here.

The retired feed cell id `collaboration-requests` (a bare `?group=collaboration-requests`, the RAW id) ends in «Ведучі» (`FeedPage`); a link that names a request (`?item=`) still opens its sheet. The cell it aliases to — «Студії → Запити», the teacher's own SENT requests — stays where it is. The menu block «Люди» of the space no longer carries a row «Співпраця»: «Ведучі» is that row.

## Purpose

**The teachers a studio owns** — a «студійний інструктор» is a teacher *without* a platform account, just a
display name the studio is responsible for (#1414, `StudioInstructor`). This page is the **roster**: the durable
place a practitioner sees the instructors they have created and adds more.

It exists because creation was previously **invisible**. The §4a create surface (`/practitioner/instructors/new`)
persisted the instructor correctly but then navigated to `/practitioner/venues`, which lists **spaces only** — so a
successfully-created instructor appeared nowhere and «нічого не сталося» was the rational read (#3335, verified by a
live repro: the row was written every time). This roster is the missing "it appears in the instructor list" the
create flow always assumed.

## Archetype — a practitioner management route, sibling to Venues

This is a **management list**, which canon normally folds into a feed cell (`page-canon.md` §6). It is a **dedicated
route** for the same reason `/practitioner/venues` is: it is the practitioner facet's own management surface for a
set of studio-owned entities, with a `/new` create sub-route, and it is the create flow's landing. Instructors ↔
spaces are the exact sibling pair — «Простори» and «Інструктори» are the two things a studio authors on the
practitioner facet. It is not a `/admin/*` operational table and carries no toolbar / bespoke row-action language.
Owner decision 2026-07-28 (#3335): dedicated `/practitioner/instructors` page (not a feed cell, not on Venues).

**Desktop width (#4970):** Tenant-Mobile / Tenant-Desktop, same shape as Venues — at desktop width the roster
reflows into a responsive grid (page-canon §8 "Tenant-Desktop for a self-contained list/record surface") rather
than master-detail; each row already carries its full record and there is no detail to elasticize into.

## Component inventory

- **Hero** — serif title «Викладачі» (#7052; told apart from the «Викладач» settings section by its own route/context) + one-line subtitle, with a single primary «Додати» pill (top-right on
  desktop, thumb-reachable on mobile) → `/practitioner/instructors/new`.
- **List** — one hairline-free plate row per instructor: the display name, and a leading avatar image when
  `AvatarUrl` is set (#3336) or the same person glyph as before when it is not. An unlinked row is edited (name, phone) and archived by the leader's sheet (DEC-258 D23-L2/L4, #7436 — the command side; the sheet itself is #7443); a linked row is not edited by the host (D23-L5). The screen offers only what the aggregate accepts.
- **Row delete (#4750)** — a scoped exception to DEC #3335's no-delete stance: an **unlinked** row (no
  `LinkedActorId`) shows a trailing delete affordance; a **linked** row shows none, because that row is a
  real, consented person (DEC-032) and the aggregate's own `MarkDeleted` refuses it — the row action must
  match the domain guard, not merely hide a button that would throw. Deleting opens the canon
  confirm-before-destructive `<dialog>` (component-canon §4/§10, `TelegramSettingsBody`'s convention — a
  permanent removal earns the dialog, not an inline two-press warning). A row still referenced by a
  `ScheduleSlot` also refuses (`scheduling.instructor_delete_referenced`) — surfaced as
  an inline error on the roster, not a crash; the client cannot pre-check this cheaply, so the action is
  offered and may still fail server-side.
- **End collaboration (#5505)** — a **linked** row whose collaboration is still live (Active|Paused)
  carries a trailing affordance in the same slot the delete uses, and the two are **mutually exclusive
  by row state**, mirroring the domain: a placeholder may be deleted, a consented person may not — what
  a studio may end is the *collaboration*, and the row survives it. `cancel` glyph, not `close`: this
  terminates a relation, it does not remove a row. Offered only when a live collaboration is actually
  there to end, never on "linked" alone — the unlink runs asynchronously through the outbox, so a row
  can read as linked while its collaboration is already Ended, and a key that would be refused must not
  be offered (#2520) — and only to a viewer who can act as the studio at all: this folder's default
  policy is the wider `PractitionerOrHost` (#4376) and a studio's own Teacher carries the tenant claim
  without the `Host` role, so without that condition they would see the key on every colleague's row and
  be refused on every click. Opens the same canon confirm `<dialog>` (component-canon §4/§10) the delete uses,
  carrying a **required** reason (`FlowSelect`, fixed localized list — the studio picks a sentence, it
  does not type a code) and stating in the body what ending does *not* touch. Confirm stays disabled
  until a reason is chosen; a domain refusal (`already_terminal`, `not_a_party`) shows inline and keeps
  the dialog open, `TelegramSettingsBody`'s convention. Who may end at all: DEC-128 / `AGENTS.md` →
  the practitioner-first blueprint §4 — **either party**, and the aggregate decides which party the
  caller is, not this page.
- **Pending collaboration requests (#5544)** — a plate ABOVE the roster listing the practitioners who
  asked this studio for space (`/practitioner/find-space`, #4785), each with **Прийняти / Відхилити**.
  It exists because DEC-129 made an invitation answerable only by its addressee: the practitioner may
  no longer accept their own request, and before this **no studio surface could see one** — the roster's
  own read is Active|Paused, and the by-tenant query had no UI at all. Without this block the ruling
  would have stranded every request until its sender withdrew it. Placed above the roster because it is
  the only thing on this page with someone waiting on the other end; rendered **only when non-empty**,
  since a permanent «requests» heading over nothing is a standing false alarm. Each row names a
  **person** — the requester's display name, joined once per distinct actor the way `TenantName` is on
  the mirror surface — because a request identified by a guid is not one anybody can answer; a profile
  that fails to resolve falls back to a neutral label rather than dropping the row, since refusing to
  render a request is refusing to answer it. **No confirm dialog**, unlike ending and vouching: both
  outcomes are reversible in the way that matters (a declined request can be sent again, an accepted
  collaboration can be ended), so a confirm would tax the common case for nothing.
- **Vouch for (#5544)** — the same trailing slot, **before** the end key when both are offered, and
  the only ADDITIVE act on a roster row: the `trust` glyph, not `cancel`. Offered when the viewer can
  act as the studio (the same `Host` condition the end key uses), the row's live collaboration is
  **Active** — a paused collaboration is not a working relation to vouch for — and the studio has not
  vouched for them yet, since it can be done exactly once. It **moved here from the practitioner's own
  collaborations page** (DEC-129): the ledger entry is keyed to the *studio's* actor, so the person
  pressing it there was the person being endorsed, staking someone else's Довіра on themselves.
  Opens the same canon confirm `<dialog>`, with **no reason field** — an endorsement needs no
  justification, which is exactly what separates it from ending — and an **affirmative** confirm key
  (`--take-ink`, not rose — the plain `--take` is a fill and does not clear AA as text, which
  `InkContrastGuardTests` caught on this very line): this is the one thing this page asks about that adds rather than removes.
  Its body says the thing that actually matters: the entry goes into an **append-only** trust ledger
  and cannot be undone, only compensated. A refusal (`not_the_studio`, `poruka_already_granted`,
  `not_active`) renders inline and keeps the dialog open, as ending's does.
- **Confirm placement (#5505)** — the confirm `<dialog>` (both of them, one class) is a **bottom sheet
  below 768px and CENTRED above it**, where it used to sit 24px off the viewport floor. The reason
  field's listbox opens downward and sat ~60px above the dialog's own bottom edge, so bottom-anchored
  it had nowhere to go: measured at 1440, two of four reason options were not painted. The dialog also
  carries `overflow: visible` — a `<dialog>`'s UA default is `overflow: auto`, which is what clipped
  them — and caps at `85dvh` with the **body copy**, not the dialog, as the scroll box, so the field and
  the actions are always reachable on a short viewport.
- **End notice (#5505)** — after a successful end, a quiet `role="status"` line above the list. It
  exists because the row deliberately **stays**: the collaboration ended, the studio's own roster entry
  for that teacher did not, and the unlink that removes the person's link is asynchronous — so without
  this line the click reads as «нічого не сталося», the exact defect #3335 created this page to close.
  It states the same thing the confirm body promised: the classes already in the schedule stay with the
  studio.
- **Vouching notice (#5544)** — the mirror of the end notice, and for the same reason: vouching for them
  changes nothing visible on the row (the key simply stops being offered), so without a `role="status"`
  line the click reads as nothing having happened. This one also names where the record went, because
  it is the only act on this page that cannot be taken back.
- **Unlinked note (#4850)** — DEC-032 is a deliberate consent gate, not a defect: `LinkedActorId` stays
  null until the practitioner *themselves* accepts a `StudioCollaboration` — a studio cannot set it
  unilaterally, and the aggregate has no command that would. But the roster gave that state no surface: an
  unlinked row rendered identically to a linked one, so the studio had no way to learn that the class never
  reaches the follower feed, the teacher's public profile, or the studio's own public page (`GetStudentFeedHandler`
  resolves followers only through `GetByLinkedActorIdsAsync`; both public surfaces render the same way).
  An **unlinked** row (no `LinkedActorId`) now carries a small info note under the name — same idiom as
  `CreateSlotPage`'s `.cs-mismatch` (an icon + a quiet remark, `--sumi-3`, never a colored badge): it states
  what the row does not reach and that inviting the person to collaborate is what changes it. A **linked**
  row carries no note — the mechanism is working as intended and needs no caption.
- **Empty state** — message + an «Додати викладача» CTA.
- **Loading** — two skeleton rows matching final row height (zero layout shift).

## Create form (`/practitioner/instructors/new`)

Single line-field (Name, required) plus, since #3336, an optional **avatar** upload: `FlowUpload`
(`CropShape.Square`), same control and crop step Venues' hall photo uses. **Set-once-at-creation only** —
the aggregate exposes no update command (see above), so there is deliberately no edit affordance for it
either; a person is created with or without a face and that is final until a rename/update command exists
to change it. No avatar picked = the instructor is created with `AvatarUrl: null`, rendering the roster's
person-glyph placeholder — unchanged from before #3336.

**Consequence note (#4850)** — every row this form creates starts unlinked (DEC-032; this form has no
consent to spend), so a permanent, always-shown info note sits under the Name field, same `.cs-mismatch`
idiom as the roster's own note above: it states plainly, before the studio submits, that the row is an
internal placeholder invisible to student feeds and both public surfaces until the named person joins
FlowOS and accepts a collaboration invite. It informs; it never blocks save — the placeholder is a real
and useful thing to create (assignable to a slot today) even before anyone is linked to it.

## After creating (D52-C8, #8849; board `LeadersCreated`)

`/practitioner/instructors/new` returns to this roster as `?created=<id>`: that card is drawn with a take bar and tint (`.ins-card--created`) and one toast says «Створено». A card is not a link and has no detail, so the toast has no «Відкрити» (owner 2026-10-27).

## Behaviour

- Loads the tenant roster via `IStudioInstructorClient.GetInstructorsAsync` (tenant resolved from the auth claim,
  same as VenuesPage). No tenant → the practitioner facet is not active; the page shows its empty state rather than
  a raw error (the create surface itself gates on tenant with a forbidden panel).
- **#5505/#5544** — a second, secondary read (`ICollaborationClient.GetLiveCollaborationsByTenantAsync`)
  maps each linked row to its live collaboration. The whole DTO is kept, not just its id: whether vouching
  is still available to offer depends on that row's status and its `PorukaGranted` flag. A **third**
  read (`GetPendingRequestsByTenantAsync`) feeds the requests block, in its own `try` rather than the
  same one: the two answer different questions, and losing the live map costs a row action while losing
  this one costs the studio the knowledge that somebody is waiting. Its failure costs the row action and nothing else: it is
  caught separately from the roster load, so the roster still renders and no error is shown for a
  missing affordance the studio never saw.
- «Додати» → `/practitioner/instructors/new`. On successful create, the create page navigates **back here** (not to
  `/practitioner/venues`), so the new instructor is the first thing seen — closing the #3335 loop.
- **Entry point (#4764, #7061).** The roster is reached from the Settings ring's **«Викладачі»** category
  (`docs/ui/pages/admin/settings/spec.md`; a card grid since #7061 —
  [`InstructorsSettingsBody`](../../../components/InstructorsSettingsBody/spec.md), whose «Керувати» row links here),
  not from the spaces page. The create form's parent link
  (`FlowCreatePanel` `ParentLabel`/`ParentHref`) is «Викладачі» → `/practitioner/instructors`; it named
  «Простори» → `/practitioner/venues` before, which told the user that adding a teacher was a step of
  editing a room.

- **Invitation by phone (#7437, DEC-258 D23-L3/K6) — backend only.** `IInstructorInvitationClient`
  (`InviteAsync` / `RevokeAsync` / `PreviewAsync` / `AcceptAsync`) is what the leader's sheet of #7443 calls for
  «Запросити до FlowOS». `InviteAsync` always returns the link: with an SMS key the text goes out and
  `ErrorCode` is `null`; without one (staging) `ErrorCode` is `practitioner.instructor_invitation_sms_unavailable`
  and the sheet shows the copyable link beside the explicit error, never a silent failure. A repeat reuses the
  open invitation and replaces its token. The link is `/invite/{token}`, a third token space beside the client and
  the teacher invitations. No UI lands in this change; the board and states belong to #7443.

## Required states (page-canon §8)

| State | Rendering |
|-------|-----------|
| Loading | two `.ins-skel` pulse rows |
| Empty | centred message + «Додати викладача» CTA |
| Populated | `.ins-list` of `.ins-card` name rows |
| No tenant | empty state (no crash, no raw GUID) |
| Ending (#5505) | confirm `<dialog>`; destructive key disabled while no reason is chosen and while the call is in flight (label → «Завершення…»); refusal renders inline in the dialog, success closes it and leaves the `role="status"` notice on the roster |
| Pending requests (#5544) | plate above the roster, rendered only when non-empty; both keys disabled while a call is in flight; a domain refusal (`not_invited` — someone answered first, `not_the_addressee`) renders inline under the block and the row stays until the next load |
| Vouching (#5544) | confirm `<dialog>`, no reason field; affirmative key disabled while the call is in flight (label → «Збереження…»); refusal renders inline and keeps the dialog open, success closes it, drops the key from that row and leaves a `role="status"` notice |

## Traceability

- Aggregate: `StudioInstructor` (`domain:scheduling`), created via `CreateStudioInstructorCommand` (#1414),
  deleted (unlinked + unreferenced only) via `DeleteStudioInstructorCommand` (#4750).
- Second aggregate, since #5505: `StudioCollaboration` (`domain:practitioner`) — read via
  `GetLiveCollaborationsByTenantQuery`, ended via `EndCollaborationCommand`, endorsed via
  `GrantPorukaCommand` (#5544 — the studio's own act, DEC-129/DEC-020), and answered via
  `AcceptCollaborationCommand`/`DeclineCollaborationCommand` on the pending-requests block, read with
  `GetPendingRequestsByTenantQuery` (Invited + `InitiatedBy = Practitioner` — an invitation this studio
  itself sent is the practitioner's to answer and deliberately does not appear here). The two meet only here, on
  a row: `StudioInstructor.LinkedActorId` is what a live collaboration put there (DEC-031/DEC-032), and
  ending is what takes it away (#4390). Ruling: DEC-128.
- Closes the visibility gap in #3335. Entry points: create-success landing + the Venues «Інструктори» link.

## Update #7443 (DEC-258)

Edit, archive and the invitation of a leader live in the settings category «Ведучі» (`InstructorsSettingsBody`, see its spec — *Redesign #7443*). This route keeps the pending collaboration requests; the per-row hard delete (#4750) is superseded there by the archive (hard delete stays only for a row no class references).

## The head stays, the rows scroll (#9462, page-canon §2)

The roster is a list page on the shared mechanism: the hero (title, subtitle, «Додати») stays and the cards scroll (`flow-list-scroll`). The shell keeps the position it had (24 / 32 px on a phone, 32 / 40 px from 768) because the content area no longer pads a list page.
