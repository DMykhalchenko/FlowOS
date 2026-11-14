# Google Meet links for online classes — design (DEC-406)

Trace ID: TRC-GOOGLE-INTEGRATIONS-002
Status: ratified by the owner's approving reviews of #10352 and #10354; **revised 2026-11-14 after the staging walk** (§4) — the revision is ratified by the owner's approving review of the PR that carries it.
Related: DEC-406, DEC-163 (the meeting link), DEC-232, DEC-364, google-integration-v2.md §3 item 7, #10259, G3 (#10257)

## 1. What the person does

In the event wizard, step «Де», an online or hybrid class has **two ways to give the link**: «Своє посилання» (the field, as before) or «Google Meet». **Google Meet is chosen by default when the instructor has Google connected** (owner, 2026-11-14), «Своє посилання» when not; the person can switch either way for each class, and no setting is added (the owner's rule: keep the number of settings in balance).

With «Google Meet» there is no field. On «Створити заняття» (or «Чернетка») FlowOS makes the link first — a few seconds — and the class is created **already carrying it**. If Google refuses, nothing is created and one line says so; «Своє посилання» is still there. A series keeps the pasted link (one class, one Meet); an existing class never shows its link (DEC-163).

| State | Board |
|---|---|
| Wizard, online, Google Meet chosen | `EventWhereOnlineMeet` |
| Wizard, online + offline, Google Meet chosen | `EventWhereHybridMeet` |
| Wizard, Google not connected — the option is locked, the reason in words (D41) | `EventWhereOnlineMeetOff` |

Phone boards only: the wizard has no separate 1440 board for this row; `DeskWizard` follows the same composition.

## 2. The order, and why (the domain first)

An online class **cannot exist without its link — not even as a draft**: INV-SCH-008 and the database check `ck_schedule_slots_online_link`, `(format IN ('Online','Hybrid')) = (meeting_link IS NOT NULL)`. And a link needs a Google event, which the class's own calendar push makes only when the class is **published** (a draft raises no `ScheduleCreated`). So the event cannot come from the class; the class has to come from the event:

1. **Make the event with its Meet request** (`events.insert` with `conferenceData.createRequest`, `hangoutsMeet`, `conferenceDataVersion=1`) in the instructor's calendar «FlowOS» — the Google account is the person's (G3, DEC-364), the instructor of the class, who for a studio class must be linked to a platform identity.
2. **Take the link** from the response (synchronous when measured; a short read follows if Google says `pending`).
3. **Create the class carrying the link** — the ordinary create (or draft) command; Scheduling learns nothing about Google, it receives a link as it does when a teacher pastes one.
4. **Record the event as synced** for the class (`PractitionerCalendarSyncRecord`), so the class's own push — `SlotInstructorAssigned` / `ScheduleCreated` — finds it Synced and skips.
5. **On a failure after step 1** — the class could not be created — the event is removed again.

- **Modules do not reference each other.** The order is composed in the Web layer (the create page + `GoogleMeetClient`), the same place the calendar push is. Practitioner supplies whose connection and token (`PrepareMeetEventHandler`); Integrations supplies the adapter; Scheduling creates the class.
- **Events carry no link** (`SlotMeetingLinkChanged`, DEC-163): unchanged. The link goes to Scheduling and nowhere else; it is never logged.
- **Behind** `Release.Integrations.GoogleMeetLink`, default off — **at staging too** until the walk with a real account is recorded (owner, 2026-11-14); it is switched on for the walk.

**No second event, by construction (owner, 2026-11-14).** The event is made under a Google event id derived from the id the class WILL have (`GoogleEventIds.ForSlot` — the 32 hex digits of the Guid, within Calendar's base32hex alphabet): the create page reserves the class's id before step 1 (`PendingSlotId`), the create call takes it and the class is born with it (`ScheduleSlot.Create` / `CreateDraft` accept an optional id). The class's own push inserts under the same id, so a second insert is answered **409**, which the adapter reads as «already made» and returns that event — the race between the record and the outbox cannot add an event, and the record is only bookkeeping.

## 3. What was measured

2026-11-14, Google OAuth Playground, scope `calendar.app.created` only: an insert with the Meet request and a patch adding it to an existing event both return 200 with status `success` and a `meet.google.com` link; a later full `PUT` without `conferenceData` keeps the conference with the same id (details in `google-integrations-setup.md`). No sensitive scope is needed. Not measured: what a student who is not invited meets in the room.

## 4. What the staging walk found, and the revision it caused (2026-11-14)

The first design (PRs #10357, #10360) saved the class as a draft first, then a worker made the Meet on the class's calendar event, and the draft showed «Створюємо Google Meet…» / «Не створилося» / «Вставити своє». The walk found, in order: (1) the wizard hides the choice from a teacher with no space — it saves only classes with a tenant, so a studio-less teacher never reaches it (decided separately); (2) the final pass asks for a discipline even when the class will be a draft; (3) **saving the draft with no link fails** on the database check above — the premise «a draft may be born without a link» was false; (4) and a draft has no calendar event. The owner chose «Google first, the class after». That removes the draft states, the worker and the handlers of `MeetLinkRequest`; the table `practitioner.meet_link_requests` and its entity **stay until their own PR drops them, with the row counts read first** (owner, 2026-11-14: AGENTS.md → Mutation safety rules, item 4) — on staging the table does not exist (the migration of #10357 was never applied there), so there is nothing to lose; the boards `EventOwnerMeetPending`, `EventOwnerMeetFailed`, `EventOwnerMeetOwn` are withdrawn.

## 5. The owner's answers (2026-11-14) — all still hold

1. **Default:** Google Meet when the instructor has Google connected — yes.
2. **Who gets in:** «to be looked at» — the first thing the staging walk does with a real link is open it from an account that is not the host and not invited, and write down what it meets; only that observed fact decides whether the wizard carries a line about it, and a board for it is drawn then.
3. **Hybrid:** the same two choices under «Онлайн + офлайн».
4. **A class changed later:** a moved class keeps the same Meet link (the conference belongs to the event; a full update keeps it, §3); a class switched to offline keeps it in Google and FlowOS drops its own.

## 6. Layers (stack under #10259)

1. Decisions — #10350. 2. The adapter calls — #10351. 3. This file and the boards — #10352, #10354, #10355 (merged).
4. **The first wiring** — #10357, #10360 (merged) — replaced by **the revision**: the removal of the wish, the worker and the draft rows, the migration dropping the table, `PrepareMeetEventHandler`, the rewritten `GoogleMeetClient` and the create page's order (this PR).
5. The staging walk with a real account — the checklist in `google-integrations-setup.md`; the result is recorded there. `Closes #10259` goes on the PR that records it.
