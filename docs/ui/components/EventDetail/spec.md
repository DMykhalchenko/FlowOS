# EventDetail — spec

| field | value |
|---|---|
| **Type** | `EventDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) · TRC-CALENDAR-001 |
| **Family** | **EventDetail** · [`StudentDetail`](../StudentDetail/spec.md) · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) — one detail per feed-item kind, one grammar (§6b) |
| **Vocabulary** | FeedItem (expanded) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2004, extracted from `EventDetailPage`); price row added #2245; description block added #2247; host class-conduct roster added #2278; **the roster became a body step and the «start the class» ceremony was removed in #2488** — no surface in this component is a sheet inside a sheet any more; the roster's unlinked participants became **named rows** rather than a count in #3126; the «Хто записався» step gained its «У черзі» waitlist section in #3121 |

The **expanded view of one class (slot)** — the terminal drill-in of both Стрічка (`pages/me/feed`) and the Calendar (§5, #2245). Renders inside a `FlowMasterDetail` `Detail` slot (narrow → bottom-sheet, wide → side pane) **and** as the deep-link page `/me/event/{id}`. FOCUS = the teacher's name; the class is the sub-line (#1987). Booking actions live on the **contextual nav-dock**, not an inline button row (§6b).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `SlotId` | `Guid` | — | **EditorRequired.** The slot to load. Re-loads only when it actually changes (one instance is reused across feed selections). |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. The page navigates away; a host clears its selection. |
| `OnBookingChanged` | `EventCallback` | no-op | Raised after a booking/waitlist/cancel mutates server state, so the host (feed drum / calendar) re-fetches availability. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState` (`Enter()` on load/state-change, `Exit()` on dispose).

## Content (loaded state)

- **Hero photo band** *(#2095)* — a fixed-16:9 `.ev-hero-photo` sitting above the text hero: `img` of `ScheduleSlot.CoverImageUrl` (threaded through `EventDetailDto`/`EventDetailViewModel`), set on the create/edit slot form via the same `FlowOS.Media.MediaUploadService` upload-then-store-URL pipeline as `Hall.PhotoUrl` (`IHostCalendarClient.UploadHallPhotoAsync` / `IScheduleAdminClient.UploadSlotCoverImageAsync`). **Always rendered, never conditionally omitted** — a slot with no cover image shows `.ev-hero-photo--empty`, a flat placeholder tile with a centred `FlowIcon Name="image"` glyph, so the band is a stable landmark whether or not a photo was set (never a broken-image icon, never a blank gap). page-canon §8a names this "hero photo" as part of the эталон; it was the one element #2004's extraction never actually built (see Discrepancies).
- **Hero** — studio name with **exactly one** studio-level action beside it (`edit` / `add` icon + label, right-aligned on the ctx line, never a crammed pair): **«Редагувати»** (`edit`) when the actor **hosts this tenant** (`_canEdit`), otherwise **«Стежити»** studio-follow (`add`/`check` toggle). The two are mutually exclusive — following your OWN studio is nonsense, the same shape as booking your own class (#2939), so the follow is hidden for the owner exactly as «Редагувати» is hidden for everyone else. **Teacher's name as the title**; `class · discipline` sub-line (+ «Стежити» teacher-follow, hidden on your own class). No named teacher → the class title is the focus.
- **Rows** — date + time range (`schedule` icon); hall (`room` icon, omitted when none).
- **Price** *(#2245)* — a `payment`-icon row: `Money.FromKopecks(PriceKopecks).ToDisplay()` (e.g. «250.00 UAH») when a price is set; «Безкоштовно» when the price is `0`; **row omitted** when the slot has no price (`null`).
- **Description** *(#2247)* — a plain body-copy paragraph (`.ev-desc`, not an icon row — a longer blurb, not a line-fact) rendered below the info rows and above the capacity meter, from `ScheduleSlot.Description`. **Omitted entirely** when the slot has no description (`null`/empty). Line breaks in the source text are preserved (`white-space: pre-line`); no markdown/rich-text.
- **Capacity** — «Вільно N з M» / «Немає вільних місць» + a bucketed progress meter (CSS class, not inline `style` — CSP §602).
- **Booked banner** — «Ви записані» when the actor already holds a confirmed booking.
- **Time-state line** *(#3081)* — «Заняття триває» between `StartUtc` and `EndUtc`, «Заняття вже відбулося» after `EndUtc`. Same **passive-status grammar** as «Ви проводите це заняття» above (`schedule` icon + `--sumi-3`, no `--take` fill, no pill, no border) — it reports a fact about the clock, not a commitment the viewer made and not an action. Shown to **every** viewer of a begun class, not only to the one whose booking key was withheld: *this already happened* is the same fact for a host, a booked student and a passer-by, and the issue's complaint (#3067 → #3081) is that the sheet never states it at all.
- **Booking step** and **Cancel step** (#2494) — **not sheets.** The pay-timing choice (з абонемента / оплатити зараз / оплатити після) and the cancel reason + notify-teacher toggle are **inputs**, so they render as a **step in this component's own body**, and the **dock confirms** («Назад» leaves without acting). They used to be nested `.ev-scrim`/`.ev-sheet` surfaces — a sheet inside a sheet — which `FlowMasterDetail`'s detail pane (`position: fixed; z-index: 1`, a new stacking context) buried **under the nav-dock**: visible, dimmed, unreachable. Raising `z-index` would not have fixed it and portaling would have preserved the violation; the law now forbids a detail sheet opening a sheet (component-canon §6b), and moving the input into the body removes the third layer by construction. **Conduct step** *(#2278, reshaped by #2488)* — the host roster confirm, now the third input that lives in the body rather than in a nested sheet, for exactly the same reason. **No step in this component is a sheet.**

## You cannot attend the thing you are running (#2523)

The dock offers **no booking key** — neither «Записатися» nor «Долучитись» — on a class the viewer **owns**: the **host of the class's tenant**, or its **instructor**. A practitioner taking a seat in their own class is nonsense as a commitment (you do not commit to attend the thing you are running) and it corrupts the class's capacity and attendance. Queueing for your own class is the same nonsense one step removed, so the waitlist key is withheld too.

The sheet **says why** — «Ви проводите це заняття» — rather than silently omitting the action. An unexplained missing key reads as a bug, and would send a practitioner hunting for one. This is a **passive status, not an action** (#2939): a muted line (`role-teacher` icon + `--sumi-3` text, no `--take` fill and no pill/border) so it does not read as a tappable button — visually distinct from the positive **«Ви записані»** booked banner, which keeps the `--take`-tinted confirmation pill because it reports a commitment the viewer actually made.

**The gate is OWNERSHIP, not "is a practitioner".** A teacher attending someone *else's* class is a student of that class and books it like anyone else.

**The instructor half of this rule was inert until #2719.** The rule read exactly as written above, and the host half worked — but the instructor comparison was against `EventDetailDto.InstructorActorId`, which `GetEventDetailQuery` filled with `ScheduleSlot.InstructorId`: a **studio-instructor row id**, not the person's `PlatformActorId` (ADR-0016 — an actor is a human; an instructor row is not one). A row id never equals an actor id, so the branch could not become true for anyone, and a teacher opening the class they were teaching — already in progress — was offered **«Записатися»**. The same field fed the conduct roster, so the teacher's part, and the trust signal sealed from it, were recorded against a subject that is not a person. Both were invisible: nothing threw, the roster rendered, and the only test on that projection asserted the instructor's *name*.

Before this, the dock added «Записатися» to **any** viewer of a non-full slot, with no ownership check at all.

## States

`Loading` (hero-photo + hero + 2 row + capacity skeletons, `aria-busy`; the capacity placeholder was added in #2477 — `.ev-cap` is the one content block that's unconditional in every loaded state, so its prior absence from the skeleton was the single guaranteed-present source of a height jump/jerk on resolve) · `Error` («Не вдалося завантажити подію» + «Спробувати знову» retry) · `NotFound` («Подію не знайдено») · `Loaded`. The dock always carries «Назад» (never a dead end); the state action appears only when `Loaded` (Записатися / Долучитись when full — **both only on a class that has not begun** (#3067) / Скасувати + **Перенести** when booked on a future slot), disabled while a request is in flight.

**Reschedule «Перенести»** *(#2847)* — a second dock key on a **confirmed, future** booking, beside «Скасувати». It is a **move, not a destructive act**, so it is `Primary`, not `Danger`, and it is withheld once the class has begun: rescheduling releases the original, and `Booking.Cancel` refuses a class that has already started — offering the key there would offer an action the aggregate refuses (the detail-sheet law: *the keys are the aggregate's rules*). It opens a **reschedule step in this component's body** (never a sheet, §6b): the tenant's bookable future slots — the original excluded, full slots absent — as selectable rows, and the dock confirms with «Перенести сюди». The move is an orchestrated cancel-then-rebook (`RescheduleClient`, A.5): the **new** booking is created first and the original released only on its success, so a full or failed new slot never costs the student the spot they hold. Reschedule waives the original's cancellation window (O-2 = A). The outcome is surfaced as a notice — moved · that class filled up (original unchanged) · couldn't move (original unchanged) · new booked but original not released (cancel it manually) — never silently.

**«Записатися» / «Долучитись» are withheld once the class has begun** *(#3067)* — the same rule as «Перенести» above, and it was missing three lines from where it was already stated. The Reschedule key carried the detail-sheet law explicitly; the two booking keys did not, in the same block of the same method.

The difference matters more here than a missing badge would suggest. «Перенести» was *offered* for an action the aggregate refuses — a bad offer, honestly refused on tap. «Записатися» was offered for an action **nothing** refused: `Booking.Create` never received the slot's start time, `WaitlistEntry.Join` never received it either, and `GetEventDetailQuery` returns a slot on existence alone with no status and no time filter. So a student reaching a past class from the feed, the calendar (which pages backwards with no lower bound), or a deep link could book it, and the booking was **created and confirmed**.

`ScheduleSlot.IsBookableAt` (#2805) had held this rule since — and its comment claimed *"every booking entry point asks it"* — but it is a predicate a caller must remember to invoke, not an invariant, and it was invoked by 3 of 7 entry points. The rule now lives in `Booking.Create` and `WaitlistEntry.Join` as a refusal (`booking.class_already_started`), and this surface stops offering what they refuse. That order is the point: the dock is not what makes it true.

**The sheet did not, in fact, say why (#3081).** #3067's withholding branch carries the comment *"no booking key on a class that has started — the sheet says why (below), so the absence reads as a rule rather than as a bug"* — and there was no *below*. The status block renders exactly two branches, «Ви записані» and «Ви проводите це заняття»; a begun class fell through both, so the keys vanished **silently** — the precise failure #2523's ownership rule was written to prevent, reintroduced by the fix that cited it. The comment made it invisible: it asserted the behaviour, so a reader checking that branch found the rule stated and stopped. **A comment is not a surface.** The *Time-state line* above is the missing half, and it is not merely the explanation for a withheld key — which is why it is not conditioned on the viewer having been offered one.

**Two states, and the boundary is not the gate's.** The key-withholding gates ask **has it begun** (`StartUtc`) because you cannot commit to a class already running. The line asks **has it ended** (`EndUtc`) because a class in progress is not past — telling a student mid-class that the class «відбулося» is wrong, and telling a host the same while they are marking the roster contradicts the very key («Провести заняття») the same dock is offering. So `StartUtc` opens both the withholding and «Заняття триває»; `EndUtc` turns the line into «Заняття вже відбулося». Two instants, deliberately, and component-canon §6c states the same split for the feed row so the two surfaces cannot drift apart.

**Host «Провести заняття»** *(#2278, reshaped by #2488)* — one additional dock key, host-of-this-tenant only (same `_canEdit` condition as the «Редагувати» hero link), hidden on a **cancelled** class **and on a class that has not begun**. It opens the roster as a **step in this component's own body** — never a sheet (see *Conduct is a step, not a sheet* below).

**There is no «Розпочати заняття» ceremony (#2488).** Owner ruling (smith, 2026-07-12): *a class that was not cancelled can be considered to have started.* Asking the host to confirm a fact the system already knows is a ceremony, not a decision — so opening the roster **opens the occurrence implicitly** (`OpenOccurrenceForSlotAsync`, which pre-populates it: a hired teacher distinct from the host, and every confirmed booking whose client already has a platform identity, as `Pending` parts).

**When the key appears — and why it is «has begun», not «has ended».** The ruling says to ask about conduct *after* the class, not *before* it. Read literally as *after it ENDS*, the host could not mark who came **while the class runs** — which is exactly when they do it, as people walk into the room. That reading would quietly remove a capability under cover of removing a ceremony. So the key appears from `StartUtc` onwards (during **and** after), never before: *not before the class* is the rule the ruling actually states, and a finished class keeps carrying its unfinished business below «зараз» exactly as intended.
- **Open** (the roster step): a roster list, one row per host/teacher/student part. Host is always shown as «Ви (організатор)», already `Present` (laid at `Open()`). Each `Pending` row (teacher or student) gets two actions — «Присутній» (`RecordStudentPresentAsync`/`RecordTeacherPresentAsync`) and «Не з'явився» (`RecordPartNotFulfilledAsync`, surfaces a friendly notice instead of failing silently inside the 15-minute no-show window per `AttendanceWindowPolicy.Default`). A confirmed booking whose client has **no** platform identity is not representable as a part yet (DEC-057's surrogate subject is undelivered) — those people are surfaced as **named, non-actionable rows** at the foot of the list (see *A participant no visit can be drawn for* below), never silently dropped. A «Завершити заняття» button seals via `SealOccurrenceForSlotAsync` — reuses #2277's friendly-notice pattern (`Не всі учасники підтверджені` for the pending-parts guard, etc.) instead of disabling the button client-side. **A named teacher who has not linked a platform identity** (DEC-032) gets the same treatment as an unlinked booking (#2719): they cannot be a trust subject, so they are **named in a note** — «{ім'я} ще не має облікового запису на платформі» — and not offered as a markable row. Dropping them silently would tell the host their class has no teacher; giving them a row keyed by the instructor row id was the defect. The teacher row is now built from the **part the occurrence actually holds**, not re-derived from the slot, so a host teaching their own class (no teacher part is laid at `Open()`) is not offered «Присутній» on a call the aggregate would refuse (`act.subject_already_holds_role`).
- **Sealed**: the same roster, read-only, with «Заняття завершено» in place of the seal button.

## «Хто записався» — the sign-up list, and how to reach it (#3111)

A second dock key, **«Хто записався»**, opening a **read-only step** in this component's body (component-canon §6b — a step the dock has no action for). Owner request (Danylo, 2026-07-20): a host and the class's teacher must be able to see who signed up and reach them.

**Available from the moment the class exists, before it begins and after** — which is the whole point: the host who needs to warn seven people that tomorrow's class moved cannot do it from a surface that appears only once the class has started.

**It is NOT the conduct roster, and must not be built on it.** Two independent reasons, either one sufficient:

- **Opening the roster has a side effect.** «Провести заняття» calls `OpenOccurrenceForSlotAsync`, which *opens the act occurrence* (#2488 — the ceremony was removed by making the open implicit). Hanging a pre-class list on that key would open occurrences for classes that have not happened.
- **The occurrence cannot represent the people who most need calling.** A confirmed booking whose client has no platform identity is not expressible as a part (DEC-057), so it appears only as a count in the roster. That population — a CRM client with a phone number and no app — is precisely who a host phones. A list that structurally omits them answers the wrong question.

So the source is **confirmed bookings for this slot, joined to their `Client`**, never `RosterDto`. The two lists share the **row grammar** (§0's hairline line-rows; avatar · name · sub-line · right column) and nothing else — one visual language, two sources, two steps, no shared markup pretending the data is the same.

**The row.** Avatar with element aura · name · booking state as the sub-line («Підтверджено», «У черзі», and «без облікованки» appended when the client has no platform identity — a fact the host needs, since it explains why that person gets no notification). The right column carries the **contact affordances**: a `phone` glyph linking `tel:` and a `mail` glyph linking `mailto:`, each a ≥44px target, each **omitted entirely when that contact is not held** — never a dead glyph, never a placeholder dash. Both absent → the row still renders; "we have no way to reach this person" is information, and the sub-line carries it.

**This is the first `tel:` in FlowOS**, and only the second `mailto:` (the other is the support link on `pages/account/tenant-unavailable`). The reach is a **hand-off to the device**, not an in-app message, and that is a deliberate continuation of existing rulings rather than a shortcut around them: the platform has no sender (#1967), which is why `StudentDetail`'s «Привітати» marks and does not message. Where FlowOS cannot deliver, it gets out of the way and gives the practitioner the number.

**Who may open it, and what they see.** Owner ruling (Danylo, 2026-07-20):

- **the host of the class's tenant** — names and contacts, always;
- **the class's instructor** — names and contacts, **for their own class only**;
- **everyone else** — no key, no step, no data.

The scope is per-class, not per-studio, and that is the point of the ruling rather than an implementation detail. Canon already holds that a roster is the host's and instructor's business and no one else's (§6c), but that rule is about *names and attendance*; a phone book is a materially larger disclosure. `decision-log.md:218` (option A) grants a teacher the contacts **they captured**, not the studio's client book — so a per-class window lets a hired teacher reach the people in front of them tomorrow without accumulating the studio's client list one class at a time.

**The host half rides on the ACTIVE Host facet, not mere Host membership** (#2762). Found live rather than by the suite: a host whose facet was not active was offered «Хто записався» while «Редагувати» and «Провести заняття» were correctly withheld — the studio's contact list, offered to a host browsing their own *student* feed. That is the defect #2762 fixed for «Редагувати», repeated by a key written after it, and 977 green tests did not see it. The instructor half needs no facet: teaching this class is not a role you switch into.

**Authorization is checked server-side, on the query.** The dock key's absence is not the gate — #2523's instructor comparison was inert for months because it compared a studio-instructor row id to a `PlatformActorId` (#2719), and a UI-only gate would have failed exactly as silently. The read refuses a caller who is neither, and a test asserts the refusal rather than the absence of a rendered element.

**Deliberately not here:** export (a screen you read and a file that leaves the building are different privacy postures — its own decision if wanted), bulk messaging, attendance marking (that is Conduct), and any cross-slot "who to call today" surface (see Discrepancies (1)). Cancelled bookings are absent.

**Disclosure audit is a deferred control with a trigger, not an absent one (#3128).** This step is the first surface in FlowOS that shows a client's phone and email to another person, and nothing yet records that a disclosure happened — a deliberate «not now» while exposure stays narrow (host-of-tenant + instructor-of-this-class, per-class, no export, no bulk). **Any of the "deliberately not here" items above landing — export, the Telegram mini-app reaching these contacts, a cross-slot view, or widened visibility — makes the audit required, and it ships with that change, not after.** The trigger list and the control's spec (durable + queryable, written by the read, survives client erasure, a refusal is not a disclosure) live in [`docs/architecture/privacy-and-compliance.md`](../../../architecture/privacy-and-compliance.md) → *Deferred Controls*. Widen this surface without it and a real person's contacts are handed out with no record of who looked.

**The waitlist section «У черзі» (#3121).** Its own labelled section below «Записалися», in **queue order** — the person at the top is the first a host calls when a seat frees. It shares the confirmed rows' grammar exactly (avatar · name · sub-line · tel:/mailto: reach) and differs only in the sub-line word, «У черзі». Rendered only when someone is queued: an absent section reads correctly as "no queue", which a «У черзі · 0» would not.

There is no *Waitlisted* booking — `BookingStatus` is `Requested | Confirmed | Cancelled`, and the queue is a separate aggregate (`WaitlistEntry`). So the section is a **second list, not a status on the sign-up row**: `GetSlotWaitlistQuery` (→ `IWaitlistRepository.GetQueuedBySlotAsync`, `Status == Queued`, ordered by position) answers *who is queued for this slot, in order* — a read that did not exist before, which is why the shipped step could not show it. **Promoted and expired-then-removed entries are not «У черзі»**: `ExpirePromotion` returns a lapsed offer to `Queued`, and `Remove`/`TryPromote` move an entry out of it, so the single `Status == Queued` filter is the whole rule. Both lists resolve names through the same `ICrmAdminClient.GetClientAsync` path and share the one `SignUpVisibility.MayView` gate — the waitlist is not a second, separately-authorized read.

*Prior state, kept as a scar:* the first implementation branched on a `"Waitlisted"` status string taken straight from this spec — it compiled and could never be true, a guard that cannot fail written from a section the data could not yet fill. The fix was to build the read the section needs, not to keep describing a shape the data lacks.

### A participant no visit can be drawn for (#3126)

#3120 made a visit spend at **seal**, drawn from the membership the *booking* recorded. A client with no platform account is **structurally** outside that path: no `LinkedActorId` → no `TrustSubjectRef` → no participant part → nothing to charge. They hold a confirmed booking and a membership like anyone else, so the studio is not paid for their attendance. Owner ruling (Danylo, 2026-07-20, option A): this stays a **visible** limit rather than a silent one.

#3120 delivered the half that logs (`SealedVisitConsumptionAdapter` warns, naming every confirmed booking that holds a membership but belongs to an unlinked client). **A log line is visible to whoever reads logs, which is not the studio.** This is the half a host can see, and it is the same defect shape as the unlinked teacher above: the roster showed these people as a **bare `int`** — «+1 незареєстрованих у бронях». A host cannot act on a number. It names nobody to ask, and the studio's own loss is not in it at all.

So they are **named rows at the foot of the roster list**, not a note beneath it (owner ruling on appearance, 2026-07-20). One list is *who is in the room*; a note is where things go that are not people. The rows:

- carry the person's name in the same `.ev-roster-name` column as every other row — the host reads one list, top to bottom;
- carry a **«Без облікованки»** badge, **outlined, not filled**, so it does not compete with the `Присутній`/`Не з'явився` fulfilment badges — it reports a state of the *record*, not of attendance;
- carry **no** «Присутній» / «Не з'явився» buttons, because there is no part to mark. The badge and the sub-line are what stop that absence reading as a bug (#2523's rule: an unexplained missing key sends a practitioner hunting for one);
- carry a **sub-line naming which of two different things happened.**

**The two must not read the same**, and that is the point of the sub-line rather than a detail of it:

| booking | sub-line | what it means |
|---|---|---|
| `MembershipId is not null` | «абонемент не списано» | they hold a membership the seal **could not draw on** — a visit the studio is owed and will not otherwise learn about |
| `MembershipId is null` | «без абонемента» | they owe nothing; they paid another way (pay-per-class, #3096) |

Collapsing those into one line would hide the only half that costs money — which is precisely what the count did.

**A third case: the client record does not resolve at all.** A confirmed booking whose `GetClientAsync` returns nothing has no name to render — a hard-deleted or cross-tenant CRM row. It still gets a row, labelled «Учасник без картки клієнта» with the sub-line «дані клієнта не знайдено», **and** a logged warning naming the booking id so an operator can repair it.

It would have been easy to skip this booking silently, and the first implementation of #3126 did exactly that — dropping it from *both* lists, where the old bare count had at least included it. Caught in review (Zenbook, 2026-07-20). **The PR that exists to stop people vanishing into a number must not introduce a path where one vanishes entirely**, and "we have no name for them" is not a reason to omit a body that was in the room: it is the reason the host most needs to be told. A log alone is not the answer here for the same reason it was not the answer for the other two — logs and the studio are different audiences.

**The data needs no new query.** `GetRosterForSlotAsync` already loads every confirmed booking and each booking's CRM client to resolve the linked students; the unlinked ones fall out of the same pass, and `Booking.MembershipId` is the same field `SealedVisitConsumptionAdapter` builds its `unchargeable` list from. `SignUpListClient` (#3111) is the per-person precedent — the same population, already listed by name there with `HasPlatformAccount = false`.

**The log warning stays.** Logs and the roster are different audiences answering the same question at different times: the host sees it while the class is in the room, the operator sees it afterwards while reconciling. Neither replaces the other.

### Conduct is a step, not a sheet (#2488)

The roster used to be a nested `.ev-scrim`/`.ev-sheet` **inside** this detail — a sheet inside a sheet, and the last of the three that #2494 had already fixed for booking and cancel. `FlowMasterDetail`'s detail pane is `position: fixed; z-index: 1` — **a new stacking context** — so the sheet's own `z-index: 41` meant "41 *within a layer that is itself below the dock*". It rendered **visible, dimmed and unreachable under the nav-dock**, and no number it declared could have escaped its ancestor. The same class of trap as #2467: *a rule that reads correct in isolation and is inert in its real nesting.*

Raising the z-index would not have fixed it, and portaling out would have preserved the violation. The roster is now a **step in this component's body** with the dock confirming (component-canon §6b: a detail sheet must not open a sheet) — the third layer is gone **by construction**, not by fighting a number. Fixing the layering while keeping the ceremony would have preserved the very thing that should not exist.

This replaces #2276/#2277's two dock-key stopgap outright (not a fourth surface beside it).

## Accessibility

Hero is an `<h1>`; capacity meter is `role="progressbar"` with `aria-valuenow/max`; sheets are `role="dialog"` with `aria-label`; the booked banner and notices are `role="status"`, errors `role="alert"`. Follow toggles expose `aria-pressed`.

## Composition

- **Composes:** `FlowIcon` (row icons), the nav-dock (`ShellDockState`/`FlowDock`), self-owned booking/cancel sheets.
- **Composed by:** `pages/me/feed` (drum item-open), `/calendar` + `/practitioner/calendar` (calendar drill-in, #2245), `EventDetailPage` (`/me/event/{id}` deep link).

## Discrepancies / backlog

- ~~**No hero photo, despite page-canon §8a naming one.**~~ **RESOLVED (#2095).** §8a's эталон always read "hero photo · info line-rows · capacity meter · contextual dock", but #2004's extraction (and every pass since) never built the photo — the hero was studio-context/title/teacher text only, with no `ScheduleSlot` field to source an image from. #2095 adds `ScheduleSlot.CoverImageUrl`, an upload control on the create/edit slot form (mirroring `Hall.PhotoUrl`), and the `.ev-hero-photo` band described above.
- §6b once said detail actions are inline assist rows; reconciled to the shipped nav-dock model (#2004, ratified across calendar by #2245).
- **The class-conduct roster sheet (#2278) is still a functional-but-plain surface, not a fully art-directed one.** It gives `OpenActOccurrenceCommand`/`SealActOccurrenceCommand`/`RecordStudentPresentCommand`/`RecordTeacherPresentCommand`/`RecordPartNotFulfilledCommand` their first production callers and closes the roster pre-population gap flagged in #2093/#2276/#2277 (`ExpectPart` now has a real caller: `OpenOccurrenceForSlotAsync`). Deliberately out of scope: (1) a "which classes need check-in today" list surface across multiple slots — this sheet is per-slot only, reached from an already-open EventDetail; (2) walk-in / unlinked-client **check-in** (DEC-057's surrogate `TrustSubjectRef` isn't implemented, so an unlinked confirmed booking still cannot be *marked* — **#3126 made it a named row** carrying why, which is a different thing from making it markable); (3) any editorial/visual polish pass beyond reusing the existing `.ev-sheet`/`.ev-cancel-btn` primitives. A future pass may want a dedicated entry point independent of EventDetail (e.g. a host's daily agenda) — tracked as a new issue if/when that need surfaces, not implied by this one.
- **RESOLVED (#2477).** Owner report: "the sheet/pane jerks as it opens." Root cause was scoped to EventDetail's skeleton alone, not `FlowMasterDetail` — the detail slot's own box (`.fmd-detail`) is already non-reflowing (a fixed viewport-relative band on narrow, `align-items:stretch` on wide), so the jerk was the skeleton→content swap being visibly shorter than the real content, not the outer frame resizing. `.ev-cap` fixed above. The family's other three members (`StudentDetail`/`SpaceDetail`/`PaymentDetail`) were confirmed fetch-free — all data arrives via `[Parameter]` from the already-loaded feed row, no `OnInitializedAsync`/async gate, full content on the first render — so per the loading spec's 150ms rule they correctly have **no** loading state; a skeleton there would flash-then-vanish rather than fix anything.
