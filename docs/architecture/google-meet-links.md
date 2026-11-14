# Google Meet links for online classes — design (DEC-406)

Trace ID: TRC-GOOGLE-INTEGRATIONS-002
Status: **PROPOSED — ratified by the owner's approving review of the PR that adds this file and its boards.** DEC-406 took the item; this file is how it is built.
Related: DEC-406, DEC-163 (the meeting link), DEC-232, DEC-364, google-integration-v2.md §3 item 7, #10259, G3 (#10257)

## 1. What the person does

In the event wizard, step «Де», an online or hybrid class has **two ways to give the link**: «Своє посилання» (today's field, unchanged) or «Google Meet». **Google Meet is chosen by default when the instructor has Google connected** (owner, 2026-11-14), «Своє посилання» when not; the person can switch either way for each class. With Google Meet chosen there is no field: the class is saved, and FlowOS asks Google for a Meet link on the class's calendar event. The class is a draft until the link exists (a class cannot be published without one — INV-SCH, unchanged); the host sees the state on the draft and publishes when it is ready.

| State | Board |
|---|---|
| Wizard, online, Google Meet chosen | `EventWhereOnlineMeet` |
| Wizard, online + offline, Google Meet chosen | `EventWhereHybridMeet` |
| Wizard, Google not connected — the option is disabled, the reason in words (D41) | `EventWhereOnlineMeetOff` |
| Draft, link being created — «Опублікувати» disabled, the reason on the page | `EventOwnerMeetPending` |
| Draft, Google refused — «Спробувати ще раз» · «Вставити своє» | `EventOwnerMeetFailed` |
| Draft, «Вставити своє» — the row «Посилання» becomes a field (an existing class never shows its link in the wizard, DEC-163, so the draft carries its own field) | `EventOwnerMeetOwn` |

Phone boards only: the wizard and the draft have no separate 1440 boards for this row, and `DeskWizard` / the 1440 detail follow the same composition.

## 2. Why it is shaped this way (the domain first)

- **The link belongs to the class** (`ScheduleSlot.MeetingLink`, DEC-163) and is set through the existing `SetSlotMeetingLinkCommand`. Scheduling learns nothing about Google: it receives a link, as it does when the teacher pastes one. No new field on the slot.
- **The Google account belongs to the person** (G3, DEC-364): the connection that already writes the class to the secondary calendar «FlowOS» is the one asked for the Meet link — the class's instructor, not the space. An instructor with no Google connection gets the disabled option of `EventWhereOnlineMeetOff`.
- **Modules do not reference each other.** The coordination lives in the Web composition root (the same place `PractitionerCalendarPushSyncHandlers` is): it knows the personal calendar adapter (Integrations) and the slot command (Scheduling). Integrations never calls Scheduling.
- **The event is not created twice.** The calendar push already inserts the class's event when the slot is created. The Meet request is a **patch of that event** (`events.patch` with `conferenceData.createRequest`, `conferenceDataVersion=1`), not a second insert; `InsertEventWithMeetAsync` (PR #10351) stays for the case where no event exists yet. A patch call (`AddMeetToEventAsync`) is added to the adapter in the wiring layer.
- **Events carry no link** (`SlotMeetingLinkChanged`, DEC-163): unchanged. The link is written to Scheduling and nowhere else; the calendar event keeps its Google-side conference, which only the teacher's own calendar shows.

## 3. The pieces (layer 4)

1. **`MeetLinkRequest`** — a small tenant-nullable record in Integrations (`INullableTenantOwned`, like `ActOccurrence`): the slot id (a plain Guid, no cross-module key), the instructor's `PlatformActorId`, `State` (`Pending` → `Ready` | `Failed`), attempts, last error, next attempt. One per slot; created when the wizard saves a class with «Google Meet» chosen. Append-only enum, numbers written out.
2. **A worker in Web** takes pending requests: finds the instructor's connection (none → `Failed`, reason `not_connected`), finds the class's calendar event (not yet synced by the outbox → try again later), patches it with the Meet request, then reads the link back with `GetMeetUrlAsync`. Google creates the conference asynchronously (`pending`), so the read repeats with a back-off; on `success` it calls `SetSlotMeetingLinkCommand` and marks `Ready`. A refusal that is not an expired token (403/400) is `Failed` at once, with the status kept; an expired token is refreshed once (the proven coordinator pattern).
3. **The draft's row «Посилання»** reads the request's state; «Спробувати ще раз» makes a new attempt, «Вставити своє» opens the pasted-link field and closes the request.
4. **Behind a release flag** `Release.Integrations.GoogleMeetLink`, default off, on at staging — the option is not shown with it off.

## 4. What was not verified — now measured (2026-11-14)

The one thing no document answered — **whether `calendar.app.created` allows `conferenceData` on an event in the app-created calendar** — was answered by a real call (details in `google-integrations-setup.md`): **yes.** An insert with the Meet request, and a `PATCH` adding it to an existing event, both return 200 with status `success` and a `meet.google.com` link; the creation was synchronous. And a later full-resource `PUT` (what the class push sends on every change, with no `conferenceData` and no `conferenceDataVersion`) **keeps the conference with the same id**, so the update path needs no change. No sensitive scope is involved.

Still unmeasured: what a student who is not invited meets in the room (the Calendar response carries no access setting). It is looked at on staging with a second account (§5 item 2).

## 5. Owner's answers (2026-11-14) and the rule they set

1. **Default:** Google Meet when the instructor has Google connected — **yes**. Drawn: the choice opens on «Google Meet» for a connected instructor (`EventWhereOnlineMeet`, `EventWhereHybridMeet`) and on «Своє посилання» when not (`EventWhereOnlineMeetOff`).
2. **Who gets in:** «yes, to be looked at». Not guessed here: the first thing layer 4 does after the scope check is to create a Meet on a staging account's event with no guests and write down what a student who is not invited meets (asks to join, or walks in). Only that observed fact decides whether the draft carries a line about it, and its text; a board for it is drawn then, before any code shows it.
3. **Hybrid:** **yes** — the same two choices under «Онлайн + офлайн» (`EventWhereHybridMeet`).
4. **A class changed later:** **yes** — a moved class keeps the same Meet link (the conference belongs to the event); a class switched to offline keeps it in Google and FlowOS drops its own.

**The rule the owner added: put questions to the user's discretion, but keep the number of settings in balance.** So this feature adds **no setting**: no «always use Google Meet» switch, no page of Meet options. The behaviour is a per-class choice with a sensible default (item 1), the failure state offers its two ways out on the spot (`EventOwnerMeetFailed`), and anything Google decides (who may join) is said where the person is, only when it was observed to matter.

## 6. Layers (stack under #10259)

1. Decisions — PR #10350 (merged).
2. The adapter calls — PR #10351 (merged).
3. This file and the boards — PRs #10352, #10354 (merged), the measured scope result — PR #10355 (merged).
4. **The wiring, in two parts, both behind `Release.Integrations.GoogleMeetLink`:**
   - **4a — the back end** (the wish `MeetLinkRequest` and its table, the worker `MeetLinkJob` that patches the class's calendar event, reads the link and puts it on the class through `SetSlotMeetingLinkCommand`, the adapter's patch call). Nothing shows it yet. Built from the design above; `AddMeetToEventAsync` is the patch.
   - **4b — the screens** (the wizard choice under «Де» for a single online or hybrid class, the draft's rows, «Спробувати ще раз» and «Вставити своє», the default Meet for a connected instructor). A series keeps the pasted link: one class, one Meet; a recurring Meet is its own decision.
5. The staging walk with a real account — the success path (Google and Scheduling) and what a student who is not invited meets in the room; the result is recorded in `google-integrations-setup.md`. `Closes #10259` goes here.
