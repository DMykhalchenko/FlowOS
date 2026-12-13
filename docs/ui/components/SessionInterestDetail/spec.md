# SessionInterestDetail — spec

| field | value |
|---|---|
| **Type** | `SessionInterestDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SessionInterestDetail.razor` (new — #6236/#6237) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`CollaborationRequestDetail`](../CollaborationRequestDetail/spec.md) · [`HostLeaseDetail`](../HostLeaseDetail/spec.md) — a directed, unresolved ask between two actors, read from both sides of it |
| **Vocabulary** | FeedItem (expanded) — **session-interest** kind, `SessionInterestFeedItem` |
| **Board** | `canvas/Demand.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | Both sides shipped (#6236 practitioner, #6237 student). The hand-off from an acknowledged request to a session is spec-first #6769 — «Створити сесію» / «Відкрити сесію» below. |

The **expanded view of one `SessionInterestRequest`** — a student's signal to a practitioner, *"I'd like a session at this time"* (TRC-INTEREST-001) — read from **either side** of it. One aggregate, two viewers, the exact shape `HostLeaseDetail` already established for a lease read from landlord and grantee: **one sheet, a `Side` parameter, not two components** — §6b's family law gives a detail per item **kind**, and a session-interest signal is one kind whichever party is reading it.

FOCUS = **who, and when they'd like to meet** — the counterparty's name is the focus, the requested window is the sub-line. Not an amount and not a permission: nothing has been agreed and nothing is booked — the sheet's whole job is to carry the ask to the other side and this side's answer back.

## Why this is not `CollaborationRequestDetail` and not a booking

Different aggregate (`Relationships.SessionInterestRequest`, not `Practitioner.StudioCollaboration`), different subject (a *session* between two people, not a practitioner asking a *studio* for standing space), and a different pair of actors entirely (student ↔ practitioner, never practitioner ↔ studio) — the §6b family test. It is not a booking: no `ScheduleSlot` exists yet and none is created by any transition on this aggregate. A signal that leads somewhere becomes a session through the practitioner's own create form, reached from this sheet by the hand-off below (#6769) — the sheet creates nothing itself, and the note field exists precisely because nothing here is a commitment until that form is saved.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Request` | `SessionInterestFeedItem` | — | **EditorRequired.** The full feed row (request id, counterparty identity + display name, requested window, format, note, studio hint, status); no fetch. |
| `Side` | `SessionInterestSide` | `Practitioner` | Which party is reading. `Practitioner` → hero names the **student**, dock offers Підтвердити/Відхилити. `Student` → hero names the **practitioner**, dock offers Відкликати. It selects among the aggregate's existing guards; it does not restate them. |
| `ActorId` | `PlatformActorId` | — | **EditorRequired** (as built; named `PractitionerId` in #6236 and renamed when the student side made it a per-`Side` identity). The actor the act is made *as* — the practitioner or the student; the handlers refuse any other with `relationships.interest_request_not_found`. |
| `OnResolved` | `EventCallback<Guid>` *(as built for the practitioner side, #6236)* | no-op | Raised after a **successful** answer, carrying the resolved request's id. The practitioner's cell (`GetPractitionerOpenInterestRequestsQuery` only ever returns `Open` rows) **drops** the row on either answer, so there is no resolved state to read back and show — the callback originally specced to carry a read-back `SessionInterestRequestDto` had nothing to carry. The student's cell (#6237) keeps a withdrawn row (`GetStudentInterestRequestsQuery` returns every status), and its caller **reloads the cell** to show the state the store holds rather than trusting one inferred — so the same id-only payload sufficed on both sides. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |
| `OnOpenSession` | `EventCallback<Guid>` | no-op | **Student side (#6769).** Raised by «Відкрити сесію» with `Request.LinkedSessionId`; the hosting feed replaces the sheet with that session's own detail, the way a booking sheet's class row does. |

Actions morph the nav-dock via `ShellDockState`, like every §6b sibling — no per-detail button row.

## Content

- **Hero, by side** — `Practitioner`: the **student's** display name as the focus (resolved by the client, never a raw `PlatformActorId`; an unresolvable actor falls back to the same generic localized label the sibling sheets use). `Student`: the **practitioner's** display name as the focus. Either way the ctx eyebrow is the localized status word (очікує відповіді / підтверджено / відхилено / скасовано / термін минув) and the sub-line is the requested window, formatted the same way `EventDetail`/`SlotDetail` render a class's start (day + time, studio clock) — a **single instant**, not a range: `RequestedWindow` carries no end.
- **Studio hint** — when `StudioHintId` is set, one muted line naming the studio the student had in mind («Бажана студія: <назва>»), resolved by the client from the tenant; omitted entirely when null. It is a hint the student left for context, never a scope: nothing about the request is tenant-owned (`IPlatformOwned`, DEC-011 (only its InstructorAssignment part is DEC-031's) — a dependent practitioner with no tenant of their own is exactly who this signal must still reach), so the hint changes nothing about who can act.
- **Note** — the student's free text (`MaxNoteLength` 500), rendered verbatim as a quoted body line when present; omitted entirely when null, never rendered as an empty quote box.
- **Error** — a localized domain error under the body (`flow-inline-message-error`) when the transition is refused; the dock re-enables.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721). The hero is the counterparty alone (the student, or for the student's own sheet the practitioner); it no longer has an eyebrow or a sub-line.

- **The state is said ONCE**: on the practitioner's sheet as a plain line under the name («Очікує вашої відповіді», then «Підтверджено»), no badge (boards `FeedInterestSheet` / `FeedInterestSheetAck`, D52-X63l); on the student's, one badge with the request's own status — «Очікує відповіді» (**wait**) · «Підтверджено» (**ok**) · «Відхилено», «Відкликано», «Строк минув» (**term**).
- **Facts** are labelled rows: **Коли** (days and part of day, «вт, чт · вечір»; a request sent with a date shows its day and time), **Формат** (#6768 — «Індивідуальне» or «Групове», what the student chose when proposing; always present, on **both** sides, directly under the time) and **Студія** (the hint — only when it resolves; it stays context, never a scope). The studio hint used to be a muted sentence («Бажана студія: …»); that string is retired.
- The student's note (a quote) and the decision sentence (acknowledge / decline-ask) are prose, unchanged.

## Format (#6768)

The request carries the format the student asked for — `SessionFormat` (`Individual` / `Group`), owner decision 3 on #6763. The sheet states it as a **labelled fact**, never a badge (the one badge is the request's state) and never a control: it is the student's choice, read-only for both viewers, exactly like the window. The words come from `SessionInterestFormatter.FormatLabel` — the same strings the two proposing surfaces offer in their picker, so what the student chose and what either side later reads cannot differ. A request sent before the field existed reads as `SessionInterestRequest.DefaultFormat`. The format is a plain value about the session, not about the addressee: it does not change who may answer or which keys the dock offers.

## From «Потребує дії» (D52-X63l, #12147)

An addressed open request stands in the teacher’s «Потребує дії» as «вт, чт · <name> · запит · Відповісти» (board `ActualSeekRequest`), on «Актуальне» and «Події», until it is answered, withdrawn or expired. The key opens this component in a sheet over the page (`SessionRequestSheet`): no «Назад», the keys over the page’s dock and, from 768px, in the sheet. Opening it marks the request’s notification read. Dark behind `Release.Relationships.Seek`.

## Dock

| State (Side="Practitioner") | The dock offers |
|---|---|
| **Open** | «Назад» + **«Підтвердити»** (primary, `success-check`) + **«Відхилити»** *(Danger, `cancel`)* |
| **Open, «Відхилити» tapped** | «Назад» + **one** Danger «Підтвердити» (`check`) and a line asking «Відхилити цей запит? Це не можна скасувати.» — **the acknowledge key is not offered while the question is open** |
| a transition is in flight | the acting key shows "…" and disables; the other stays as-is |
| **Acknowledged just now, in this sheet (#6769)** | «Назад» + **«Створити сесію»** (primary, `plus`). The line under the name reads «Підтверджено», the decision sentence is replaced by the next-move sentence, and the sheet **stays open** — see *From an acknowledged request to a session*. «Назад» here drops the row from the inbox (`OnResolved`), exactly as an answer used to |
| resolved (Declined/Withdrawn/Expired, or Acknowledged on a reopened sheet) | «Назад» only — reachable only if the sheet is reopened after the practitioner's own inbox query has moved on, since that query returns Open rows alone |

| State (Side="Student") | The dock offers |
|---|---|
| **Open** | «Назад» + **«Відкликати»** (primary — `Withdraw` takes no argument, so one tap is the whole act) |
| a transition is in flight | the acting key shows "…" and disables; «Назад» stays |
| **Acknowledged, with a session linked (#6769)** — `Request.LinkedSessionId` is set | «Назад» + **«Відкрити сесію»** (primary, `calendar`) |
| resolved (Acknowledged with no session yet, Declined, Withdrawn, Expired) | «Назад» only |

### Why there is exactly one key per state

Asked of the aggregate, not assumed (`SessionInterestRequest.cs`). Every transition — `Acknowledge()`, `Decline()`, `Withdraw()` — is legal **only from `Open`**; each calls the same private `EnsureOpen()`, which throws `relationships.interest_request_not_open` otherwise. So a resolved request offers no acting key on either side — there is nothing left the domain will honour, and offering one anyway is the #2520 shape this law exists to prevent. **Acknowledge/Decline are absent on the Student side and Withdraw is absent on the Practitioner side** for the actor-gating reason, not the state one: the application handlers (`AcknowledgeSessionInterestHandler`/`DeclineSessionInterestHandler`/`WithdrawSessionInterestHandler`) each load the row and check the acting actor against `PractitionerId`/`StudentId` **before** calling the aggregate, refusing a mismatch with `relationships.interest_request_not_found` — the same code a genuinely missing request returns. That conflation is deliberate (not sourced from an issue comment — read directly off the handler code for this task): a wrong-party caller learns nothing about a request that isn't theirs to see, the same non-disclosure shape a 404 gives an unauthorized read anywhere else in the platform. Each side's own query only ever returns rows addressed to the viewer, so the sheet itself never has to make this check — it is the handlers' floor, not a gate this component re-implements.

**Why the acknowledge key leaves the dock during the decline confirmation (found live, #6236).** Both keys are labelled «Підтвердити» — one confirms the *student's request*, the other confirms the *decline* — and with both on the dock a real click on the intended decline-confirm answered the request the practitioner meant to refuse (the database read `Acknowledged`). Two keys with one word and opposite meanings is a mis-tap by construction, so the confirmation step shows one. «Назад» leaves the sheet and reopening starts from the plain dock.

**«Відхилити» is `Danger`, confirmed, and does not share a glyph with «Назад»** (family law #3, per this task's own instruction) — it carries `cancel`, the glyph the family already standardized on for a destructive key (#2621: `BookingDetail`/`SlotDetail`/`MembershipDetail`). **«Відкликати» is `Primary`, not `Danger`** — the same judgement `CollaborationRequestDetail`'s own «Скасувати пропозицію» already recorded for the identical shape (a student/practitioner retracting their *own* unanswered ask, where a fresh ask costs nothing to send again, unlike forfeiting a waitlist position): retracting a session-interest signal loses no scarce resource, so it does not carry the Danger tint or a confirmation step. Recorded here rather than decided silently, matching how `WaitlistDetail`'s own Danger-vs-Primary call is recorded in [the family spec's Discrepancies](../DetailSheet/spec.md#discrepancies) rather than restated on every sheet that makes it.

## From an acknowledged request to a session (#6769)

Owner decision 2 on #6763. «Підтвердити» keeps its meaning — it records that the practitioner has seen the ask and is open to it, and it still creates nothing. What changes is that the sheet no longer ends there.

**Practitioner.** The acknowledge succeeds and the sheet **stays open** in the acknowledged state (it used to close and drop the row at once). The dock becomes «Назад» + **«Створити сесію»**. The key navigates to the venue-less create form — [`/practitioner/events/new`](../../pages/practitioner/events/new/spec.md) — with the request carried in the URL:

| Param | Value | Why |
|---|---|---|
| `date`, `time` | the requested instant on the **studio's clock** (`StudioTime`), `yyyy-MM-dd` / `HH:mm` | the form's own wall-clock contract (#3750) — a UTC instant here would land the form hours off |
| `type` | `individual` when the student asked for «Індивідуальне»; `class` when «Групове» | the requested format; `class` is explicit because a bare `student` implies `individual` |
| `student` | the student's `PlatformActorId` — **individual only** | a group class names no one person, and the form books a named student in |
| `discipline` | the request's discipline (catalogue name), only when it names one | D52-X63: the class is created with what the request asks for; the form chooses it only when the teacher's picker holds it. A request without a date still carries no `date` / `time` (D52-X63l) |
| `interest` | the request id | lets the form link the session it saves back to this request |

**Always the venue-less form** (owner ruling 2026-10-01, asked on #6769). A session-interest signal is person-to-person and platform-scoped (DEC-011): the student is a platform actor, not a CRM client, so the studio form would have to *create* a linked CRM client — a write before Save and a consent question (DEC-032) for a student who only proposed a session. A practitioner with a studio can still switch to «У студії» inside the form; that switch carries the date only. Nothing here creates a slot: the form is the existing one, and **Save** is the only act.

**What the form does with `interest`.** After a successful save — and, for an individual session, after the named student is booked — it calls `LinkSessionInterestToSessionCommand` (#6794) with the new slot's id. This hand-off is composed in `src/Web`: `Relationships` gains no reference to `Scheduling`, and no handler creates a slot by itself. A link that fails never rolls the slot back; the practitioner stays on the form with the reason, the same rule the student booking already follows.

**The student.** The linked session is recorded on the request (`LinkedSessionId`). On the student's «Інтерес» row sheet, once it is set, the dock offers **«Відкрити сесію»**; it raises `OnOpenSession` and the feed shows that session's detail in place of this sheet. Until it is set the sheet is «Назад» only, as before. The student learns of the acceptance by the notification half of the task (#6796), not by this sheet.

**Known limit.** The practitioner's inbox query returns `Open` rows only, so a request acknowledged and then left (sheet closed before «Створити сесію») leaves the cell and the key is no longer reachable from it. The practitioner can still create the session from the calendar, but it will not be linked. Widening the query to acknowledged-and-unlinked rows is a Relationships change outside this task's scope and is recorded under *Open*.

## What this sheet deliberately does not offer

- **No booking, no scheduling action of its own, no reply message.** The aggregate creates nothing and arranges nothing — `Acknowledge` only records that the practitioner has seen and is open to the ask. The sheet offers the *way to* a session (the hand-off above) but never makes one: the session exists only when the practitioner saves the create form. It still offers no channel back to the student, the same way `CollaborationRequestDetail` offers none to the studio it asked.
- **No edit of the requested window, format or note.** `SessionInterestRequest` exposes no mutator for any of them (only `Request`/`Acknowledge`/`Decline`/`Withdraw`/`Expire`): changing what was asked means withdrawing this one and sending a fresh request, the same "re-ask is a new instance" shape `HostLeaseDetail` and `CollaborationRequestDetail` both already use for their own asks.
- **No visibility into a silently-refused request.** #6226's owner-decision comment (2026-09-25) notes a `FollowBlock` refuses a request at *creation* time with a generic, undisclosed outcome — that request never becomes a row either cell projects, so this sheet never renders it and carries no state for it.

## Open

- **A request acknowledged and then left has no way back to «Створити сесію» (#6769).** The inbox returns `Open` only (above). Widening `GetPractitionerOpenInterestRequestsQuery` to include acknowledged-and-unlinked rows would close it; not done here, flagged for the owner.
- ~~Which glyph for «Підтвердити».~~ **Resolved (#6236): `success-check`** — in `FlowIcon.razor`'s registry (verified against its `@switch`, not guessed), and distinct from the `check` glyph the Danger confirm step carries.
- **Studio-hint resolution when the hinted tenant is gone or the practitioner has no visibility into it.** `StudioHintId` is a bare reference, not ownership (ADR-0016's `FollowedRef` precedent) — an unresolvable or inaccessible tenant should fall back to a generic label the same way an unresolvable counterparty name does, but no sibling sheet has had to resolve a *third-party* reference like this one before, so the exact fallback copy is left to the implementer rather than invented here. **As built (#6236): the hint line is omitted when the tenant does not resolve** — a muted context line carries no information worth a placeholder, and «Бажана студія: Студія» would say nothing.

The sender writes the note in `ProposeSessionSheet` («Кілька слів викладачу · необовʼязково», 200, addressed requests only, D52-X63n); a repeat of an open request replaces it, a request to everyone stores none.

## A request that names a space (D52-X63z, #12806)

The same row of «Потребує дії» opens `SpaceSessionInterestDetail` when the request names a space and no teacher (boards `SpaceInterestSheet`, `SpaceInterestSheetDecline`, `DeskSpaceInterestSheet`).
The space's owner or administrator has two keys: «Створити заняття» (the event wizard with the request's format, days, time and discipline; nobody is booked and nothing is linked — the person is told of a matching class, D52-X63q) and «Відхилити» (a confirmation step, `FlowConfirmStep`).
A request that is no longer open closes its stored action item when the sheet reads it.
