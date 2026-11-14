# Google Meet links for online classes — design (DEC-406)

Trace ID: TRC-GOOGLE-INTEGRATIONS-002
Status: **PROPOSED — ratified by the owner's approving review of the PR that adds this file and its boards.** DEC-406 took the item; this file is how it is built.
Related: DEC-406, DEC-163 (the meeting link), DEC-232, DEC-364, google-integration-v2.md §3 item 7, #10259, G3 (#10257)

## 1. What the person does

In the event wizard, step «Де», an online class has **two ways to give the link**: «Своє посилання» (today's field, unchanged — the default) or «Google Meet». With Google Meet chosen there is no field: the class is saved, and FlowOS asks Google for a Meet link on the class's calendar event. The class is a draft until the link exists (a class cannot be published without one — INV-SCH, unchanged); the host sees the state on the draft and publishes when it is ready.

| State | Board |
|---|---|
| Wizard, Google Meet chosen | `EventWhereOnlineMeet` |
| Wizard, Google not connected — the option is disabled, the reason in words (D41) | `EventWhereOnlineMeetOff` |
| Draft, link being created — «Опублікувати» disabled, the reason on the page | `EventOwnerMeetPending` |
| Draft, Google refused — «Спробувати ще раз» · «Вставити своє» | `EventOwnerMeetFailed` |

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

## 4. What is not verified, and the rule if it fails

The one thing no document answered: **whether `calendar.app.created` allows `conferenceData` on an event in the app-created calendar.** Google's scope page and the create-events guide are silent (the guide's example uses the full `calendar` scope). It is answered by one real call on a connected staging account — the first thing layer 4 does, before anything else is built on it. If Google refuses, **the item returns to the owner**: the only scopes that would carry it are sensitive ones, and G3/G3b removed `calendar.events` from the registered list for exactly that reason. It is not added on the agent's own.

Also unverified, and recorded as such: that a later full-resource `events.update` of the class (the push does it on every change) **keeps** the conference when `conferenceDataVersion` is not sent (Google's guide warns about the opposite when it is 1). Layer 4 checks it on staging; if the conference is lost, the update restates it.

## 5. Questions for the owner (decide on the boards)

1. **Default.** The wizard defaults to «Своє посилання» and Google Meet is the second choice. Should Meet be the default when the instructor has Google connected?
2. **Who gets in.** A Meet room made on a calendar event with no guests may make students «ask to join» and the teacher admit them, depending on the Google account's settings. FlowOS cannot change this. Is that acceptable, or should the host be told on the draft («учні можуть чекати, поки ви їх впустите»)? Not verified which default applies to a personal account.
3. **Hybrid classes.** `Онлайн + офлайн` also carries a link. The boards draw only `Онлайн`; the same two choices would apply to hybrid. Confirm.
4. **A class changed later.** A change to the class's time moves the Google event; the Meet link stays the same (the conference belongs to the event). A class switched to offline keeps the link in Google, and FlowOS drops its own. Confirm.

## 6. Layers (stack under #10259)

1. Decisions — PR #10350 (merged when the owner approves).
2. The adapter calls — PR #10351.
3. **This file and the four boards** (docs only, approved by the owner before any `src/Web` change).
4. The wiring: the scope check on staging first, then `MeetLinkRequest`, the worker, the wizard choice, the draft row — behind the flag.
5. The staging walk with a real account; the result is recorded in `google-integrations-setup.md`. `Closes #10259` goes here.
